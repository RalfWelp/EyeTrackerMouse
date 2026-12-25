// DrgGazeBridge - Deep Rock Galactic mod for Project Heimdall (stage D0).
//
// Scope:
//   - heartbeat to Heimdall every 500 ms (drg_heartbeat)
//   - D1: camera, session and enemies on screen at 60 Hz (drg_frame), damage,
//     death, shots and mission start/end (drg_event); see FrameSource.hpp
//   - aim-path spike: report the local player's control rotation every frame
//     (drg_rot) and rotate it on a hotkey, either in one step (F7) or with a
//     limited angular speed (F8). tools/aim-spike.ps1 measures the SendInput
//     alternative against the same drg_rot stream.
// Game data (drg_frame), events and the lock return channel follow in D1 to
// D3; see docs/ROADMAP.md, section 3.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <format>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include <DynamicOutput/DynamicOutput.hpp>
#include <Input/KeyDef.hpp>
#include <Mod/CppUserModBase.hpp>
#include <Unreal/AActor.hpp>
#include <Unreal/Hooks/Hooks.hpp>
#include <Unreal/UFunction.hpp>
#include <Unreal/UObject.hpp>
#include <Unreal/UObjectGlobals.hpp>

#include "FrameSource.hpp"

using namespace RC;
using namespace RC::Unreal;

namespace
{
    constexpr const char* kModVersion = "0.5.3";
    constexpr const char* kHost = "127.0.0.1";
    constexpr uint16_t kAppPort = 47322;
    constexpr auto kHeartbeatInterval = std::chrono::milliseconds(500);

    // Spike parameters.
    constexpr float kStepYawDeg = 10.0f;       // F7: one-step rotation
    constexpr float kSmoothYawDeg = 45.0f;     // F8: total smooth rotation
    constexpr float kSmoothMaxDegPerS = 180.0f;
    constexpr float kSmoothEaseDeg = 8.0f;     // slow down within this distance
    constexpr float kSmoothTolDeg = 0.05f;
    constexpr double kFindControllerEveryS = 1.0;

    // UE 4.27 FRotator: three floats, in this order.
    struct Rot
    {
        float Pitch;
        float Yaw;
        float Roll;
    };

    auto now_us() -> int64_t
    {
        static const int64_t freq = [] {
            LARGE_INTEGER f{};
            QueryPerformanceFrequency(&f);
            return f.QuadPart;
        }();
        LARGE_INTEGER c{};
        QueryPerformanceCounter(&c);
        return static_cast<int64_t>(static_cast<double>(c.QuadPart) * 1'000'000.0 / static_cast<double>(freq));
    }

    auto normalize_deg(float a) -> float
    {
        a = std::fmod(a + 180.0f, 360.0f);
        if (a < 0.0f)
        {
            a += 360.0f;
        }
        return a - 180.0f;
    }
} // namespace

class DrgGazeBridge : public CppUserModBase
{
  private:
    // Networking (shared by the heartbeat thread and the game thread).
    SOCKET m_sock{INVALID_SOCKET};
    sockaddr_in m_target{};
    std::mutex m_send_mutex{};
    std::atomic<uint64_t> m_seq{0};

    std::atomic<bool> m_unreal_ready{false};
    std::jthread m_heartbeat{};

    // Game-thread state.
    UObject* m_controller{nullptr};
    UFunction* m_set_control_rotation{nullptr};
    double m_since_find_s{kFindControllerEveryS};
    bool m_smooth_active{false};
    float m_smooth_target_yaw{0.0f};
    int64_t m_smooth_start_us{0};

    DrgGaze::FrameSource m_frames{[this](const std::string& msg) { send(msg); }, [] { return now_us(); }};

    static auto next_seq(void* self) -> uint64_t
    {
        return ++static_cast<DrgGazeBridge*>(self)->m_seq;
    }

    // Requests from the input thread, consumed on the game thread.
    std::atomic<bool> m_req_step{false};
    std::atomic<bool> m_req_smooth{false};

    auto send(const std::string& msg) -> void
    {
        if (m_sock == INVALID_SOCKET)
        {
            return;
        }
        std::scoped_lock lock(m_send_mutex);
        // Fire and forget: nobody listening is normal (Heimdall not running).
        sendto(m_sock, msg.data(), static_cast<int>(msg.size()), 0, reinterpret_cast<const sockaddr*>(&m_target), sizeof(m_target));
    }

    auto open_socket() -> void
    {
        WSADATA wsa{};
        if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0)
        {
            Output::send<LogLevel::Error>(STR("[DrgGazeBridge] WSAStartup failed\n"));
            return;
        }
        m_sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
        if (m_sock == INVALID_SOCKET)
        {
            Output::send<LogLevel::Error>(STR("[DrgGazeBridge] socket() failed: {}\n"), WSAGetLastError());
            return;
        }
        m_target.sin_family = AF_INET;
        m_target.sin_port = htons(kAppPort);
        inet_pton(AF_INET, kHost, &m_target.sin_addr);
    }

    auto run_heartbeat(std::stop_token stop) -> void
    {
        while (!stop.stop_requested())
        {
            send(std::format(R"({{"k":"drg_heartbeat","v":1,"seq":{},"mod":"{}","unreal":{},"pc":{}}})",
                             ++m_seq,
                             kModVersion,
                             m_unreal_ready.load() ? "true" : "false",
                             m_controller ? "true" : "false"));
            for (auto waited = std::chrono::milliseconds(0); waited < kHeartbeatInterval && !stop.stop_requested();
                 waited += std::chrono::milliseconds(50))
            {
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
            }
        }
    }

    // The local player's controller is the one whose 'Player' is a LocalPlayer.
    // As host there are further PlayerControllers for the other players.
    auto find_local_controller() -> UObject*
    {
        std::vector<UObject*> controllers{};
        UObjectGlobals::FindAllOf(STR("PlayerController"), controllers);
        for (UObject* pc : controllers)
        {
            if (!pc)
            {
                continue;
            }
            auto* player = pc->GetValuePtrByPropertyNameInChain<UObject*>(STR("Player"));
            if (player && *player && (*player)->GetClassPrivate()->GetName().find(STR("LocalPlayer")) != StringType::npos)
            {
                return pc;
            }
        }
        return nullptr;
    }

    auto read_rotation(Rot& out) -> bool
    {
        if (!m_controller)
        {
            return false;
        }
        auto* rot = m_controller->GetValuePtrByPropertyNameInChain<Rot>(STR("ControlRotation"));
        if (!rot)
        {
            return false;
        }
        out = *rot;
        return true;
    }

    auto set_rotation(const Rot& r) -> void
    {
        if (!m_controller || !m_set_control_rotation)
        {
            return;
        }
        Rot params = r;
        m_controller->ProcessEvent(m_set_control_rotation, &params);
    }

    auto on_tick(float dt) -> void
    {
        m_since_find_s += dt;
        if (!m_controller && m_since_find_s >= kFindControllerEveryS)
        {
            m_since_find_s = 0.0;
            m_controller = find_local_controller();
            m_set_control_rotation = m_controller ? m_controller->GetFunctionByNameInChain(STR("SetControlRotation")) : nullptr;
            if (m_controller)
            {
                Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] local controller: {}\n"), m_controller->GetFullName());
            }
        }

        m_frames.tick(m_controller, dt, &DrgGazeBridge::next_seq, this);

        Rot rot{};
        if (!read_rotation(rot))
        {
            m_req_step = false;
            m_req_smooth = false;
            m_smooth_active = false;
            return;
        }

        if (m_req_step.exchange(false))
        {
            Rot target = rot;
            target.Yaw = normalize_deg(rot.Yaw + kStepYawDeg);
            set_rotation(target);
            send(std::format(R"({{"k":"drg_spike","v":1,"seq":{},"t_us":{},"event":"step","from_yaw":{:.3f},"to_yaw":{:.3f}}})",
                             ++m_seq, now_us(), rot.Yaw, target.Yaw));
        }

        if (m_req_smooth.exchange(false) && !m_smooth_active)
        {
            m_smooth_active = true;
            m_smooth_target_yaw = normalize_deg(rot.Yaw + kSmoothYawDeg);
            m_smooth_start_us = now_us();
            send(std::format(R"({{"k":"drg_spike","v":1,"seq":{},"t_us":{},"event":"smooth_start","from_yaw":{:.3f},"to_yaw":{:.3f}}})",
                             ++m_seq, m_smooth_start_us, rot.Yaw, m_smooth_target_yaw));
        }

        if (m_smooth_active)
        {
            const float remaining = normalize_deg(m_smooth_target_yaw - rot.Yaw);
            if (std::fabs(remaining) <= kSmoothTolDeg)
            {
                m_smooth_active = false;
                const int64_t t = now_us();
                send(std::format(R"({{"k":"drg_spike","v":1,"seq":{},"t_us":{},"event":"smooth_done","yaw":{:.3f},"ms":{:.1f}}})",
                                 ++m_seq, t, rot.Yaw, static_cast<double>(t - m_smooth_start_us) / 1000.0));
            }
            else
            {
                // Limited speed, eased near the target, never overshooting.
                float speed = kSmoothMaxDegPerS * std::min(1.0f, std::fabs(remaining) / kSmoothEaseDeg);
                speed = std::max(speed, 5.0f);
                const float step = std::min(std::fabs(remaining), speed * dt);
                Rot target = rot;
                target.Yaw = normalize_deg(rot.Yaw + std::copysign(step, remaining));
                set_rotation(target);
            }
        }

        send(std::format(R"({{"k":"drg_rot","v":1,"seq":{},"t_us":{},"dt":{:.5f},"pitch":{:.4f},"yaw":{:.4f}}})",
                         ++m_seq, now_us(), dt, rot.Pitch, rot.Yaw));
    }

    auto forget_controller() -> void
    {
        m_frames.reset();
        m_controller = nullptr;
        m_set_control_rotation = nullptr;
        m_smooth_active = false;
        m_since_find_s = kFindControllerEveryS;
    }

  public:
    DrgGazeBridge() : CppUserModBase()
    {
        ModName = STR("DrgGazeBridge");
        ModVersion = STR("0.5.3");
        ModDescription = STR("Project Heimdall gaze bridge for Deep Rock Galactic");
        ModAuthors = STR("Ralf Welp");

        open_socket();
        m_heartbeat = std::jthread([this](std::stop_token stop) { run_heartbeat(stop); });

        // Input thread: only set requests; the game thread applies them.
        register_keydown_event(Input::Key::F7, [this] { m_req_step = true; });
        register_keydown_event(Input::Key::F8, [this] { m_req_smooth = true; });

        Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] loaded (F7: step {} deg, F8: smooth {} deg)\n"), kStepYawDeg, kSmoothYawDeg);
    }

    ~DrgGazeBridge() override
    {
        m_heartbeat.request_stop();
        if (m_heartbeat.joinable())
        {
            m_heartbeat.join();
        }
        if (m_sock != INVALID_SOCKET)
        {
            closesocket(m_sock);
        }
        WSACleanup();
    }

    auto on_unreal_init() -> void override
    {
        m_unreal_ready = true;

        Hook::RegisterEngineTickPostCallback([this](auto&, UEngine*, float dt, bool) { on_tick(dt); },
                                             {false, false, STR("DrgGazeBridge"), STR("Tick")});

        // A level change destroys the controller: drop the cached pointer first.
        Hook::RegisterLoadMapPreCallback([this](auto&, UEngine*, FWorldContext&, FURL, UPendingNetGame*, FString&) { forget_controller(); },
                                         {false, true, STR("DrgGazeBridge"), STR("LoadMap")});
        Hook::RegisterEndPlayPreCallback(
                [this](auto&, AActor* actor, EEndPlayReason) {
                    if (actor && actor == m_controller)
                    {
                        forget_controller();
                    }
                    else if (actor)
                    {
                        m_frames.on_end_play(actor);
                    }
                },
                {false, true, STR("DrgGazeBridge"), STR("EndPlay")});

        Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] Unreal initialized, tick hook installed\n"));
    }
};

#define DRG_GAZE_BRIDGE_API __declspec(dllexport)
extern "C"
{
    DRG_GAZE_BRIDGE_API CppUserModBase* start_mod()
    {
        return new DrgGazeBridge();
    }

    DRG_GAZE_BRIDGE_API void uninstall_mod(CppUserModBase* mod)
    {
        delete mod;
    }
}
