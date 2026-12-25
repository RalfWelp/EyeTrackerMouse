// DrgGazeBridge - Deep Rock Galactic mod for Project Heimdall.
//
// Scope:
//   - heartbeat to Heimdall every 500 ms (drg_heartbeat)
//   - D1: camera, session and enemies on screen at 60 Hz (drg_frame), damage,
//     death, shots and mission start/end (drg_event); see FrameSource.hpp
//   - D3: aim lock on commands from Heimdall (lock/release on port 47323), status
//     as drg_lock; see AimLock.hpp
// The D0 aim-path spike (F7/F8 rotation, drg_rot) was removed in 0.6.0: F8 is also
// Heimdall's pause key. See docs/ROADMAP.md, section 3.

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

#include "AimLock.hpp"
#include "FrameSource.hpp"

using namespace RC;
using namespace RC::Unreal;

namespace
{
    constexpr const char* kModVersion = "0.6.0";
    constexpr const char* kHost = "127.0.0.1";
    constexpr uint16_t kAppPort = 47322;
    constexpr auto kHeartbeatInterval = std::chrono::milliseconds(500);

    constexpr double kFindControllerEveryS = 1.0;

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

    DrgGaze::FrameSource m_frames{[this](const std::string& msg) { send(msg); }, [] { return now_us(); }};
    DrgGaze::AimLock m_lock{[this](const std::string& msg) { send(msg); }, [] { return now_us(); }};

    static auto next_seq(void* self) -> uint64_t
    {
        return ++static_cast<DrgGazeBridge*>(self)->m_seq;
    }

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
        m_lock.tick(m_controller, m_set_control_rotation, m_frames, dt, &DrgGazeBridge::next_seq, this);
    }

    auto forget_controller() -> void
    {
        m_lock.reset();
        m_frames.reset();
        m_controller = nullptr;
        m_set_control_rotation = nullptr;
        m_since_find_s = kFindControllerEveryS;
    }

  public:
    DrgGazeBridge() : CppUserModBase()
    {
        ModName = STR("DrgGazeBridge");
        ModVersion = STR("0.6.0");
        ModDescription = STR("Project Heimdall gaze bridge for Deep Rock Galactic");
        ModAuthors = STR("Ralf Welp");

        open_socket();
        m_heartbeat = std::jthread([this](std::stop_token stop) { run_heartbeat(stop); });

        m_lock.start();
        if (!m_lock.listening())
        {
            Output::send<LogLevel::Error>(STR("[DrgGazeBridge] lock port {} unavailable; aim lock disabled\n"), DrgGaze::kLockPort);
        }

        Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] loaded {}\n"), STR("0.6.0"));
    }

    ~DrgGazeBridge() override
    {
        m_lock.stop();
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
