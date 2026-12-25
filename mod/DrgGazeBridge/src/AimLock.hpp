// Aim lock (stage D3, docs/ROADMAP.md, sections 3.5 and 3.6). Heimdall decides which
// enemy to lock and sends "lock" about every 10-25 ms while it wants the lock (the
// message is also the heartbeat) and "release" when it stops. The mod turns the control
// rotation towards the enemy's box centre every engine tick, with a limited angular speed
// that eases near the target, and keeps following it. It releases on its own when no lock
// message came for kHeartbeatTimeoutUs, when the target is gone, when the player moves
// the mouse (rotation changed by more than the lock's override threshold between our own
// steps), and it refuses locks outside solo and private lobbies.
#pragma once

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <format>
#include <functional>
#include <mutex>
#include <optional>
#include <string>
#include <thread>

#include "FrameSource.hpp"

namespace DrgGaze
{
    constexpr uint16_t kLockPort = 47323;
    constexpr int64_t kHeartbeatTimeoutUs = 250'000;
    constexpr double kStatusIntervalS = 1.0 / 30.0;
    constexpr float kPi = 3.14159265f;

    // UE 4.27 FRotator: three floats in this order.
    struct LockRot
    {
        float Pitch;
        float Yaw;
        float Roll;
    };

    inline auto normalize_deg(float a) -> float
    {
        a = std::fmod(a + 180.0f, 360.0f);
        if (a < 0.0f)
        {
            a += 360.0f;
        }
        return a - 180.0f;
    }

    // Minimal readers for the flat JSON messages from Heimdall (no nesting, no escapes in
    // the values we read). Return nullopt when the key is missing or malformed.
    inline auto json_string(const std::string& msg, const char* key) -> std::optional<std::string>
    {
        const std::string pattern = std::format("\"{}\":\"", key);
        size_t start = msg.find(pattern);
        if (start == std::string::npos)
        {
            return std::nullopt;
        }
        start += pattern.size();
        size_t end = msg.find('"', start);
        if (end == std::string::npos || end - start > 64)
        {
            return std::nullopt;
        }
        return msg.substr(start, end - start);
    }

    inline auto json_number(const std::string& msg, const char* key) -> std::optional<double>
    {
        const std::string pattern = std::format("\"{}\":", key);
        size_t start = msg.find(pattern);
        if (start == std::string::npos)
        {
            return std::nullopt;
        }
        start += pattern.size();
        char* end = nullptr;
        const double value = std::strtod(msg.c_str() + start, &end);
        if (end == msg.c_str() + start || !std::isfinite(value))
        {
            return std::nullopt;
        }
        return value;
    }

    class AimLock
    {
      public:
        using Sender = std::function<void(const std::string&)>;
        using Clock = std::function<int64_t()>;

        AimLock(Sender send, Clock now_us) : m_send(std::move(send)), m_now_us(std::move(now_us))
        {
        }

        ~AimLock()
        {
            stop();
        }

        auto start() -> void
        {
            m_sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
            if (m_sock == INVALID_SOCKET)
            {
                return;
            }
            sockaddr_in addr{};
            addr.sin_family = AF_INET;
            addr.sin_port = htons(kLockPort);
            inet_pton(AF_INET, "127.0.0.1", &addr.sin_addr);
            DWORD timeout_ms = 100;
            setsockopt(m_sock, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout_ms), sizeof(timeout_ms));
            if (bind(m_sock, reinterpret_cast<const sockaddr*>(&addr), sizeof(addr)) != 0)
            {
                closesocket(m_sock);
                m_sock = INVALID_SOCKET;
                return;
            }
            m_receiver = std::jthread([this](std::stop_token stop) { receive(stop); });
        }

        auto stop() -> void
        {
            m_receiver.request_stop();
            if (m_receiver.joinable())
            {
                m_receiver.join();
            }
            if (m_sock != INVALID_SOCKET)
            {
                closesocket(m_sock);
                m_sock = INVALID_SOCKET;
            }
        }

        [[nodiscard]] auto listening() const -> bool
        {
            return m_sock != INVALID_SOCKET;
        }

        // Level change: the controller and all pawns are gone.
        auto reset() -> void
        {
            if (m_active)
            {
                finish("level_change");
            }
            m_have_set = false;
        }

        // Game thread, every engine tick.
        auto tick(UObject* controller, UFunction* set_rotation, FrameSource& frames, float dt, uint64_t (*next_seq)(void*), void* seq_ctx) -> void
        {
            m_next_seq = next_seq;
            m_seq_ctx = seq_ctx;
            m_since_status_s += dt;
            Command cmd{};
            {
                std::scoped_lock lock(m_mutex);
                cmd = m_command;
            }
            const int64_t now = m_now_us();

            // A new lock (generation) from Heimdall; generations we ended ourselves stay ended.
            if (cmd.locking && cmd.generation > m_done_generation && cmd.generation != m_generation)
            {
                m_generation = cmd.generation;
                m_target = cmd.target;
                m_active = true;
                m_have_set = false;
                m_external_deg = 0.0f;
                if (!frames.lock_allowed())
                {
                    finish("refused_public_lobby");
                    return;
                }
                status("active", 0.0f);
            }
            if (!m_active)
            {
                return;
            }
            if (!cmd.locking || cmd.generation != m_generation)
            {
                finish(cmd.reason.empty() ? "released" : cmd.reason);
                return;
            }
            if (now - cmd.received_us > kHeartbeatTimeoutUs)
            {
                finish("heartbeat_timeout");
                return;
            }
            if (!frames.lock_allowed())
            {
                finish("refused_public_lobby");
                return;
            }
            if (!controller || !set_rotation)
            {
                finish("no_controller");
                return;
            }
            auto* rot_ptr = controller->GetValuePtrByPropertyNameInChain<LockRot>(STR("ControlRotation"));
            Vec3 cam{}, target{};
            if (!rot_ptr || !frames.locate(controller, m_target, cam, target))
            {
                finish("target_lost");
                return;
            }
            const LockRot rot = *rot_ptr;

            // Player input since our last step: the rotation moved away from what we set.
            // The sum decays with a time constant of 0.2 s, so slow drift does not add up.
            if (m_have_set)
            {
                const float ext_yaw = normalize_deg(rot.Yaw - m_last_set.Yaw);
                const float ext_pitch = normalize_deg(rot.Pitch - m_last_set.Pitch);
                m_external_deg = m_external_deg * std::exp(-dt / 0.2f) + std::sqrt(ext_yaw * ext_yaw + ext_pitch * ext_pitch);
                if (m_external_deg > cmd.override_deg)
                {
                    finish("user_mouse");
                    return;
                }
            }

            const float dx = target.X - cam.X, dy = target.Y - cam.Y, dz = target.Z - cam.Z;
            const float horizontal = std::sqrt(dx * dx + dy * dy);
            if (horizontal < 1.0f && std::fabs(dz) < 1.0f)
            {
                finish("target_lost");
                return;
            }
            const float want_yaw = std::atan2(dy, dx) * 180.0f / kPi;
            const float want_pitch = std::atan2(dz, horizontal) * 180.0f / kPi;
            const float err_yaw = normalize_deg(want_yaw - rot.Yaw);
            const float err_pitch = normalize_deg(want_pitch - normalize_deg(rot.Pitch));
            const float err = std::sqrt(err_yaw * err_yaw + err_pitch * err_pitch);

            LockRot next = rot;
            if (err > cmd.tol_deg)
            {
                // Limited speed, eased within ease_deg, never overshooting.
                float speed = cmd.max_deg_s * std::min(1.0f, err / std::max(cmd.ease_deg, 0.01f));
                speed = std::max(speed, 5.0f);
                const float step = std::min(err, speed * dt);
                next.Yaw = normalize_deg(rot.Yaw + err_yaw / err * step);
                next.Pitch = normalize_deg(normalize_deg(rot.Pitch) + err_pitch / err * step);
                LockRot params = next;
                controller->ProcessEvent(set_rotation, &params);
            }
            m_last_set = next;
            m_have_set = true;
            if (m_since_status_s >= kStatusIntervalS)
            {
                status(err > cmd.tol_deg ? "turning" : "holding", err);
            }
        }

      private:
        struct Command
        {
            bool locking{false};
            uint64_t generation{0};
            std::string target{};
            std::string reason{};
            float max_deg_s{360.0f};
            float ease_deg{6.0f};
            float tol_deg{0.3f};
            float override_deg{2.0f};
            int64_t received_us{0};
        };

        Sender m_send;
        Clock m_now_us;
        SOCKET m_sock{INVALID_SOCKET};
        std::jthread m_receiver{};
        std::mutex m_mutex{};
        Command m_command{};

        // Game-thread state.
        bool m_active{false};
        uint64_t m_generation{0};
        uint64_t m_done_generation{0};
        std::string m_target{};
        LockRot m_last_set{};
        bool m_have_set{false};
        float m_external_deg{0.0f};
        double m_since_status_s{0.0};
        uint64_t (*m_next_seq)(void*){nullptr};
        void* m_seq_ctx{nullptr};

        auto receive(std::stop_token stop) -> void
        {
            char buffer[2048];
            while (!stop.stop_requested())
            {
                const int n = recv(m_sock, buffer, sizeof(buffer) - 1, 0);
                if (n <= 0)
                {
                    continue; // timeout or error; check the stop token again
                }
                const std::string msg(buffer, static_cast<size_t>(n));
                const auto kind = json_string(msg, "k");
                const auto generation = json_number(msg, "lock");
                if (!kind || !generation || *generation < 1)
                {
                    continue;
                }
                std::scoped_lock lock(m_mutex);
                if (*kind == "lock")
                {
                    const auto target = json_string(msg, "target_id");
                    if (!target)
                    {
                        continue;
                    }
                    m_command.locking = true;
                    m_command.generation = static_cast<uint64_t>(*generation);
                    m_command.target = *target;
                    m_command.reason.clear();
                    m_command.max_deg_s = static_cast<float>(std::clamp(json_number(msg, "max_deg_s").value_or(360.0), 10.0, 2000.0));
                    m_command.ease_deg = static_cast<float>(std::clamp(json_number(msg, "ease_deg").value_or(6.0), 0.1, 45.0));
                    m_command.tol_deg = static_cast<float>(std::clamp(json_number(msg, "tol_deg").value_or(0.3), 0.01, 5.0));
                    m_command.override_deg = static_cast<float>(std::clamp(json_number(msg, "override_deg").value_or(2.0), 0.1, 45.0));
                    m_command.received_us = m_now_us();
                }
                else if (*kind == "release" && static_cast<uint64_t>(*generation) == m_command.generation)
                {
                    m_command.locking = false;
                    m_command.reason = json_string(msg, "reason").value_or("released");
                }
            }
        }

        auto finish(const std::string& reason) -> void
        {
            m_active = false;
            m_done_generation = std::max(m_done_generation, m_generation);
            m_have_set = false;
            send_status("released", 0.0f, reason);
        }

        auto status(const char* state, float err) -> void
        {
            m_since_status_s = 0.0;
            send_status(state, err, "");
        }

        auto send_status(const char* state, float err, const std::string& reason) -> void
        {
            if (!m_next_seq)
            {
                return;
            }
            m_send(std::format(R"({{"k":"drg_lock","v":1,"seq":{},"t_us":{},"lock":{},"state":"{}","target_id":"{}","err_deg":{:.2f},"ext_deg":{:.2f}{}}})",
                               m_next_seq(m_seq_ctx), m_now_us(), m_generation, state, m_target, err, m_external_deg,
                               reason.empty() ? std::string() : std::format(R"(,"reason":"{}")", reason)));
        }
    };
} // namespace DrgGaze
