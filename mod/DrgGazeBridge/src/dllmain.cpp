// DrgGazeBridge - Deep Rock Galactic mod for Project Heimdall (stage D0).
//
// Minimal version: sends a heartbeat over UDP localhost to Heimdall so the app
// can show "DRG connected". Game data (drg_frame), events and the lock return
// channel follow in D1 to D3; see docs/ROADMAP.md, section 3.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>

#include <atomic>
#include <chrono>
#include <cstdint>
#include <format>
#include <string>
#include <thread>

#include <DynamicOutput/DynamicOutput.hpp>
#include <Mod/CppUserModBase.hpp>

using namespace RC;

namespace
{
    constexpr const char* kModVersion = "0.1.0";
    constexpr const char* kHost = "127.0.0.1";
    constexpr uint16_t kAppPort = 47322;
    constexpr auto kHeartbeatInterval = std::chrono::milliseconds(500);
} // namespace

class DrgGazeBridge : public CppUserModBase
{
  private:
    std::atomic<bool> m_unreal_ready{false};
    std::jthread m_sender{};

    auto run_sender(std::stop_token stop) -> void
    {
        WSADATA wsa{};
        if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0)
        {
            Output::send<LogLevel::Error>(STR("[DrgGazeBridge] WSAStartup failed\n"));
            return;
        }

        SOCKET sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
        if (sock == INVALID_SOCKET)
        {
            Output::send<LogLevel::Error>(STR("[DrgGazeBridge] socket() failed: {}\n"), WSAGetLastError());
            WSACleanup();
            return;
        }

        sockaddr_in target{};
        target.sin_family = AF_INET;
        target.sin_port = htons(kAppPort);
        inet_pton(AF_INET, kHost, &target.sin_addr);

        Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] Heartbeat -> {}:{}\n"), to_wstring(kHost), kAppPort);

        uint64_t seq = 0;
        while (!stop.stop_requested())
        {
            const std::string msg = std::format(R"({{"k":"drg_heartbeat","v":1,"seq":{},"mod":"{}","unreal":{}}})",
                                                ++seq,
                                                kModVersion,
                                                m_unreal_ready.load() ? "true" : "false");
            // Fire and forget: nobody listening is normal (Heimdall not running).
            sendto(sock, msg.data(), static_cast<int>(msg.size()), 0, reinterpret_cast<const sockaddr*>(&target), sizeof(target));

            for (auto waited = std::chrono::milliseconds(0); waited < kHeartbeatInterval && !stop.stop_requested();
                 waited += std::chrono::milliseconds(50))
            {
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
            }
        }

        closesocket(sock);
        WSACleanup();
    }

    static auto to_wstring(const char* s) -> std::wstring
    {
        return std::wstring(s, s + std::char_traits<char>::length(s));
    }

  public:
    DrgGazeBridge() : CppUserModBase()
    {
        ModName = STR("DrgGazeBridge");
        ModVersion = STR("0.1.0");
        ModDescription = STR("Project Heimdall gaze bridge for Deep Rock Galactic");
        ModAuthors = STR("Ralf Welp");

        m_sender = std::jthread([this](std::stop_token stop) { run_sender(stop); });
        Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] loaded\n"));
    }

    ~DrgGazeBridge() override
    {
        m_sender.request_stop();
        if (m_sender.joinable())
        {
            m_sender.join();
        }
    }

    auto on_unreal_init() -> void override
    {
        m_unreal_ready = true;
        Output::send<LogLevel::Verbose>(STR("[DrgGazeBridge] Unreal initialized\n"));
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
