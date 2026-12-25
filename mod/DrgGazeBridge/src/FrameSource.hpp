// Builds drg_frame (camera, session, enemies on screen) and drg_event messages on the
// game thread. Stage D1, see docs/ROADMAP.md, sections 3.1 and 3.5. Class names were
// verified against the D0 header dump (section 3.7).
#pragma once

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <Windows.h>

#include <algorithm>
#include <charconv>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <format>
#include <functional>
#include <string>
#include <unordered_map>
#include <vector>

#include <Unreal/FWeakObjectPtr.hpp>
#include <Unreal/UObjectGlobals.hpp>

#include "Reflect.hpp"

namespace DrgGaze
{
    // EPawnAttitude (FSD_enums.hpp): Friendly 0, Neutral 1, Hostile 2.
    constexpr uint8_t kAttitudeHostile = 2;
    constexpr double kFrameIntervalS = 1.0 / 60.0;
    constexpr double kRescanIntervalS = 1.0;
    constexpr size_t kMaxEnemies = 64;
    constexpr float kMaxDistance = 15000.0f; // 150 m in Unreal units (cm)
    // Visibility rays (stage D2): the nearest on-screen enemies get five traces each,
    // to points inside the view-aligned box (centre, top, bottom, left, right).
    constexpr size_t kRayEnemies = 8;
    constexpr float kRayInsetSide = 0.6f;    // of the horizontal half-width
    constexpr float kRayInsetHeight = 0.7f;  // of the vertical half-extent
    constexpr float kRayEndToleranceCm = 20.0f; // a hit this close to the end point counts as free

    inline auto narrow(const StringType& s) -> std::string
    {
        std::string out;
        out.reserve(s.size());
        for (auto c : s)
        {
            // Class and map names are ASCII; replace anything else instead of escaping.
            out.push_back(c >= 0x20 && c < 0x7F && c != '"' && c != '\\' ? static_cast<char>(c) : '_');
        }
        return out;
    }

    inline auto finite(float v) -> bool
    {
        return std::isfinite(v);
    }

    // UE 4.27 TArray layout, for passing an array parameter that the callee only reads.
    struct RawArray
    {
        void* data;
        int32_t num;
        int32_t max;
    };

    // A raw pointer plus a weak reference (object index and serial number). EndPlay does
    // not cover every object we hold: FindAllOf also returns actors that have already
    // ended and only wait for garbage collection, so their memory can go away without
    // another callback. The weak reference tells whether the object still exists without
    // touching its memory.
    struct Ref
    {
        UObject* ptr{nullptr};
        FWeakObjectPtr weak{};

        Ref() = default;
        explicit Ref(UObject* object) : ptr(object), weak(object)
        {
        }

        // False once the object is destroyed, pending kill or unreachable.
        [[nodiscard]] auto valid() const -> bool
        {
            return ptr && weak.Get() == ptr;
        }
    };

    class FrameSource
    {
      public:
        using Sender = std::function<void(const std::string&)>;
        using Clock = std::function<int64_t()>;

        FrameSource(Sender send, Clock now_us) : m_send(std::move(send)), m_now_us(std::move(now_us))
        {
        }

        // Level change: all actor pointers become invalid.
        auto reset() -> void
        {
            m_pawns.clear();
            m_tracked.clear();
            m_weapons.clear();
            m_functions.clear();
            m_game_instance = Ref{};
            m_kismet = Ref{};
            m_ignore.clear();
            m_since_scan_s = kRescanIntervalS;
        }

        auto on_end_play(UObject* actor) -> void
        {
            m_pawns.erase(actor);
            m_tracked.erase(actor);
            m_weapons.erase(actor);
        }

        auto tick(UObject* controller, float dt, uint64_t (*next_seq)(void*), void* seq_ctx) -> void
        {
            m_since_frame_s += dt;
            m_since_scan_s += dt;
            if (!controller)
            {
                return;
            }
            if (m_since_scan_s >= kRescanIntervalS)
            {
                m_since_scan_s = 0.0;
                rescan();
            }
            if (m_since_frame_s < kFrameIntervalS)
            {
                return;
            }
            m_since_frame_s = 0.0;
            prune();
            update_shots(controller, next_seq, seq_ctx);
            build_frame(controller, next_seq, seq_ctx);
        }

        [[nodiscard]] auto last_frame_bytes() const -> size_t
        {
            return m_last_frame_bytes;
        }

        // Aim lock (stage D3) only solo or in a private lobby; public lobbies are refused.
        // From the last frame's session; false until a frame was built.
        [[nodiscard]] auto lock_allowed() const -> bool
        {
            return m_lock_allowed;
        }

        // Camera location and the aim point (box centre) of a tracked, hostile, living enemy
        // by its frame id ("e_<hex address>"). The address is only looked up, never
        // dereferenced unless it is a pawn we still hold.
        auto locate(UObject* controller, const std::string& id, Vec3& cam_pos, Vec3& target) -> bool
        {
            if (!controller || id.size() < 3 || id.rfind("e_", 0) != 0)
            {
                return false;
            }
            uintptr_t address = 0;
            const char* end = id.data() + id.size();
            auto [ptr, ec] = std::from_chars(id.data() + 2, end, address, 16);
            if (ec != std::errc{} || ptr != end)
            {
                return false;
            }
            auto* pawn = reinterpret_cast<UObject*>(address);
            auto held = m_pawns.find(pawn);
            auto t = m_tracked.find(pawn);
            if (held == m_pawns.end() || !held->second.valid() || t == m_tracked.end() || !t->second.hostile || !t->second.alive)
            {
                return false;
            }
            UObject* camera = nullptr;
            if (auto* p = controller->GetValuePtrByPropertyNameInChain<UObject*>(STR("PlayerCameraManager")))
            {
                camera = *p;
            }
            if (!camera)
            {
                return false;
            }
            Call location(camera, m_functions.get(camera, STR("GetCameraLocation")));
            if (!location.invoke() || !location.result(cam_pos))
            {
                return false;
            }
            Call bounds(pawn, m_functions.get(pawn, STR("GetActorBounds")));
            bounds.set(STR("bOnlyCollidingComponents"), true);
            Vec3 extent{};
            return bounds.invoke() && bounds.get(STR("Origin"), target) && bounds.get(STR("BoxExtent"), extent) &&
                   finite(target.X) && finite(target.Y) && finite(target.Z);
        }

      private:
        struct Tracked
        {
            Ref health{};
            float last_health{-1.0f};
            bool alive{true};
            bool hostile{false};
        };

        struct Enemy
        {
            UObject* pawn;
            StringType cls;
            Vec3 origin;
            Vec3 extent;
            float dist;
        };

        Sender m_send;
        Clock m_now_us;
        FunctionCache m_functions{};
        struct Weapon
        {
            Ref ref{};
            int32_t last_clip{-1}; // -1: unknown
        };

        std::unordered_map<UObject*, Ref> m_pawns{};
        std::unordered_map<UObject*, Tracked> m_tracked{};
        std::unordered_map<UObject*, Weapon> m_weapons{};
        Ref m_game_instance{};
        Ref m_kismet{};                   // Default__KismetSystemLibrary, for LineTraceSingle
        std::vector<UObject*> m_ignore{}; // own pawn and weapons, rebuilt each frame
        int64_t m_last_ray_us{0};
        double m_since_frame_s{0.0};
        double m_since_scan_s{kRescanIntervalS};
        std::string m_last_map{};
        bool m_last_in_mission{false};
        size_t m_last_frame_bytes{0};
        bool m_lock_allowed{false};

        // Pawns and weapons appear and disappear constantly; a periodic scan adds new
        // ones, EndPlay and prune() remove destroyed ones.
        auto rescan() -> void
        {
            std::vector<UObject*> found{};
            UObjectGlobals::FindAllOf(STR("FSDPawn"), found);
            for (UObject* pawn : found)
            {
                Ref ref{pawn};
                if (ref.valid() && !m_pawns.contains(pawn) && pawn->GetName().find(STR("Default__")) == StringType::npos)
                {
                    m_pawns.emplace(pawn, ref);
                }
            }
            found.clear();
            UObjectGlobals::FindAllOf(STR("AmmoDrivenWeapon"), found);
            for (UObject* weapon : found)
            {
                Ref ref{weapon};
                if (ref.valid() && !m_weapons.contains(weapon) && weapon->GetName().find(STR("Default__")) == StringType::npos)
                {
                    m_weapons.emplace(weapon, Weapon{ref, -1});
                }
            }
            if (!m_game_instance.valid())
            {
                m_game_instance = Ref{UObjectGlobals::FindFirstOf(STR("FSDGameInstance"))};
            }
            if (!m_kismet.valid())
            {
                m_kismet = Ref{UObjectGlobals::StaticFindObject<UObject*>(nullptr, nullptr, STR("/Script/Engine.Default__KismetSystemLibrary"))};
            }
        }

        // Drop every pointer whose object is gone (also covers a freed address that a new
        // object reuses: its serial number differs). Runs before each frame; garbage
        // collection does not run in the middle of our tick.
        auto prune() -> void
        {
            std::erase_if(m_pawns, [](const auto& entry) { return !entry.second.valid(); });
            std::erase_if(m_tracked, [this](const auto& entry) { return !m_pawns.contains(entry.first); });
            std::erase_if(m_weapons, [](const auto& entry) { return !entry.second.ref.valid(); });
            for (auto& [pawn, t] : m_tracked)
            {
                if (t.health.ptr && !t.health.valid())
                {
                    t.health = Ref{};
                }
            }
        }

        auto call_bool(UObject* obj, const CharType* fn_name, bool fallback) -> bool
        {
            Call call(obj, m_functions.get(obj, fn_name));
            bool value = fallback;
            if (call.invoke())
            {
                call.result(value);
            }
            return value;
        }

        auto tracked(UObject* pawn) -> Tracked&
        {
            auto it = m_tracked.find(pawn);
            if (it != m_tracked.end())
            {
                return it->second;
            }
            Tracked t{};
            Call attitude(pawn, m_functions.get(pawn, STR("GetAttitude")));
            uint8_t value = 0;
            if (attitude.invoke() && attitude.result(value))
            {
                t.hostile = value == kAttitudeHostile;
            }
            Call health(pawn, m_functions.get(pawn, STR("GetHealthComponent")));
            UObject* component = nullptr;
            if (health.invoke() && health.result(component))
            {
                t.health = Ref{component};
            }
            return m_tracked.emplace(pawn, t).first->second;
        }

        // Poll health: a drop is a damage event, alive -> dead a death event.
        auto update_health(UObject* pawn, Tracked& t, uint64_t (*next_seq)(void*), void* seq_ctx) -> void
        {
            if (!t.health.valid())
            {
                return;
            }
            float health = 0.0f;
            Call get(t.health.ptr, m_functions.get(t.health.ptr, STR("GetHealth")));
            if (!get.invoke() || !get.result(health) || !finite(health))
            {
                return;
            }
            bool alive = call_bool(t.health.ptr, STR("IsAlive"), true);
            const std::string id = enemy_id(pawn);
            if (t.last_health >= 0.0f && health < t.last_health - 0.01f)
            {
                m_send(std::format(R"({{"k":"drg_event","v":1,"seq":{},"t_us":{},"type":"damage","target_id":"{}","amount":{:.2f},"health":{:.2f}}})",
                                   next_seq(seq_ctx), m_now_us(), id, t.last_health - health, health));
            }
            if (t.alive && !alive)
            {
                m_send(std::format(R"({{"k":"drg_event","v":1,"seq":{},"t_us":{},"type":"death","target_id":"{}"}})",
                                   next_seq(seq_ctx), m_now_us(), id));
            }
            t.last_health = health;
            t.alive = alive;
        }

        // Poll the clip of the local player's weapons at the frame rate: a drop is a
        // "shot" event with the ammo used since the last check (continuous weapons
        // such as the flamethrower report one event per frame, not per tick).
        // Reloads and resupply raise the clip and are ignored.
        auto update_shots(UObject* controller, uint64_t (*next_seq)(void*), void* seq_ctx) -> void
        {
            UObject* pawn = nullptr;
            if (auto* p = controller->GetValuePtrByPropertyNameInChain<UObject*>(STR("Pawn")))
            {
                pawn = *p;
            }
            // The visibility rays ignore the own dwarf and the weapons it holds.
            m_ignore.clear();
            if (pawn)
            {
                m_ignore.push_back(pawn);
            }
            for (auto& [weapon, state] : m_weapons)
            {
                int32_t& last_clip = state.last_clip;
                UObject* owner = nullptr;
                if (auto* p = weapon->GetValuePtrByPropertyNameInChain<UObject*>(STR("Owner")))
                {
                    owner = *p;
                }
                auto* clip_ptr = weapon->GetValuePtrByPropertyNameInChain<int32_t>(STR("ClipCount"));
                if (!clip_ptr || !owner || (owner != pawn && owner != controller))
                {
                    last_clip = -1;
                    continue;
                }
                m_ignore.push_back(weapon);
                const int32_t clip = *clip_ptr;
                if (last_clip >= 0 && clip < last_clip)
                {
                    int32_t ammo = 0;
                    if (auto* p = weapon->GetValuePtrByPropertyNameInChain<int32_t>(STR("AmmoCount")))
                    {
                        ammo = *p;
                    }
                    m_send(std::format(R"({{"k":"drg_event","v":1,"seq":{},"t_us":{},"type":"shot","weapon":"{}","used":{},"clip":{},"ammo":{}}})",
                                       next_seq(seq_ctx), m_now_us(), narrow(weapon->GetClassPrivate()->GetName()),
                                       last_clip - clip, clip, ammo));
                }
                last_clip = clip;
            }
        }

        struct RayResult
        {
            bool free{false};
            float hit_cm{0.0f};   // distance of the blocking hit from the camera
            std::string blocker{}; // "ActorClass:Component" of the blocking hit
        };

        // One visibility trace from the camera to a point of the target (Visibility channel,
        // simple collision, own dwarf and weapons ignored). Free: nothing hit, the target
        // itself hit, or a hit within kRayEndToleranceCm of the end point.
        auto trace(UObject* controller, const Vec3& start, const Vec3& end, UObject* target, bool& ok) -> RayResult
        {
            RayResult r{};
            ok = false;
            if (!m_kismet.valid())
            {
                return r;
            }
            Call call(m_kismet.ptr, m_functions.get(m_kismet.ptr, STR("LineTraceSingle")));
            if (!call.valid())
            {
                return r;
            }
            RawArray ignore{m_ignore.data(), static_cast<int32_t>(m_ignore.size()), static_cast<int32_t>(m_ignore.size())};
            call.set(STR("WorldContextObject"), controller)
                    .set(STR("Start"), start)
                    .set(STR("End"), end)
                    .set(STR("TraceChannel"), static_cast<uint8_t>(0)) // TraceTypeQuery1 = Visibility
                    .set(STR("bTraceComplex"), false)
                    .set(STR("ActorsToIgnore"), ignore)
                    .set(STR("DrawDebugType"), static_cast<uint8_t>(0))
                    .set(STR("bIgnoreSelf"), true);
            const int32_t hit = call.offset(STR("OutHit"));
            const int32_t dist_off = call.field_offset(STR("OutHit"), STR("Distance"));
            const int32_t actor_off = call.field_offset(STR("OutHit"), STR("Actor"));
            const int32_t comp_off = call.field_offset(STR("OutHit"), STR("Component"));
            if (hit < 0 || dist_off < 0 || actor_off < 0 || comp_off < 0 ||
                static_cast<size_t>(hit + comp_off + sizeof(FWeakObjectPtr)) > call.size() || !call.invoke())
            {
                return r;
            }
            ok = true;
            FWeakObjectPtr actor_ref{}, comp_ref{};
            float dist = 0.0f;
            std::memcpy(&dist, call.data() + hit + dist_off, sizeof(float));
            std::memcpy(&actor_ref, call.data() + hit + actor_off, sizeof(FWeakObjectPtr));
            std::memcpy(&comp_ref, call.data() + hit + comp_off, sizeof(FWeakObjectPtr));
            bool blocked = false;
            if (!call.result(blocked))
            {
                // No return value reported: a hit always names the component it hit.
                blocked = comp_ref.ObjectSerialNumber != 0 || actor_ref.ObjectSerialNumber != 0;
            }
            if (!blocked)
            {
                r.free = true;
                return r;
            }
            UObject* actor = actor_ref.Get();
            const Vec3 d{end.X - start.X, end.Y - start.Y, end.Z - start.Z};
            const float length = std::sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            if ((actor && actor == target) || dist >= length - kRayEndToleranceCm)
            {
                r.free = true;
                return r;
            }
            r.hit_cm = dist;
            UObject* comp = comp_ref.Get();
            r.blocker = (actor ? narrow(actor->GetClassPrivate()->GetName()) : std::string("none")) + ":" +
                        (comp ? narrow(comp->GetName()) : std::string("none"));
            return r;
        }

        static auto enemy_id(UObject* pawn) -> std::string
        {
            return std::format("e_{:x}", reinterpret_cast<uintptr_t>(pawn));
        }

        auto project(UObject* controller, const Vec3& world, Vec2& screen) -> bool
        {
            Call call(controller, m_functions.get(controller, STR("ProjectWorldLocationToScreen")));
            call.set(STR("WorldLocation"), world).set(STR("bPlayerViewportRelative"), false);
            bool ok = false;
            return call.invoke() && call.result(ok) && ok && call.get(STR("ScreenLocation"), screen) &&
                   finite(screen.X) && finite(screen.Y);
        }

        // The game window's client area in screen pixels and its DPI scale.
        static auto game_window(RECT& client, double& scale) -> bool
        {
            struct Search
            {
                DWORD pid;
                HWND found;
            } search{GetCurrentProcessId(), nullptr};
            EnumWindows(
                    [](HWND hwnd, LPARAM lp) -> BOOL {
                        auto* s = reinterpret_cast<Search*>(lp);
                        DWORD pid = 0;
                        GetWindowThreadProcessId(hwnd, &pid);
                        wchar_t cls[64]{};
                        GetClassNameW(hwnd, cls, 64);
                        if (pid == s->pid && IsWindowVisible(hwnd) && std::wstring_view(cls) == L"UnrealWindow")
                        {
                            s->found = hwnd;
                            return FALSE;
                        }
                        return TRUE;
                    },
                    reinterpret_cast<LPARAM>(&search));
            if (!search.found || !GetClientRect(search.found, &client))
            {
                return false;
            }
            POINT origin{0, 0};
            ClientToScreen(search.found, &origin);
            OffsetRect(&client, origin.x, origin.y);
            UINT dpi = GetDpiForWindow(search.found);
            scale = dpi ? dpi / 96.0 : 1.0;
            return true;
        }

        static auto map_name(UObject* controller) -> std::string
        {
            // ".../Maps/X/LVL_Name.LVL_Name:PersistentLevel.Controller" -> "LVL_Name"
            const StringType full = controller->GetFullName();
            size_t colon = full.find(STR(':'));
            StringType path = full.substr(0, colon);
            size_t dot = path.rfind(STR('.'));
            return narrow(dot == StringType::npos ? path : path.substr(dot + 1));
        }

        auto session_json(UObject* controller, bool& in_mission) -> std::string
        {
            bool solo = false;
            bool private_server = false;
            if (m_game_instance.valid())
            {
                if (auto* p = m_game_instance.ptr->GetValuePtrByPropertyNameInChain<bool>(STR("SoloSession")))
                {
                    solo = *p;
                }
                if (auto* p = m_game_instance.ptr->GetValuePtrByPropertyNameInChain<bool>(STR("FSDPrivateServer")))
                {
                    private_server = *p;
                }
            }
            // AActor::Role: ROLE_Authority (3) on the server, AutonomousProxy (2) on a client.
            uint8_t role = 0;
            if (auto* p = controller->GetValuePtrByPropertyNameInChain<uint8_t>(STR("Role")))
            {
                role = *p;
            }
            const char* mode = solo ? "solo" : role == 3 ? "host" : "client";
            m_lock_allowed = solo || private_server;
            std::string map = map_name(controller);
            in_mission = map.find("SpaceRig") == std::string::npos && map.find("StartingScreen") == std::string::npos &&
                         map.find("Lobby") == std::string::npos;
            return std::format(R"({{"mode":"{}","in_mission":{},"private":{},"map":"{}"}})",
                               mode, in_mission ? "true" : "false", private_server ? "true" : "false", map);
        }

        auto build_frame(UObject* controller, uint64_t (*next_seq)(void*), void* seq_ctx) -> void
        {
            // Camera.
            UObject* camera = nullptr;
            if (auto* p = controller->GetValuePtrByPropertyNameInChain<UObject*>(STR("PlayerCameraManager")))
            {
                camera = *p;
            }
            if (!camera)
            {
                return;
            }
            Vec3 cam_pos{};
            Rot3 cam_rot{};
            float fov = 0.0f;
            {
                Call c(camera, m_functions.get(camera, STR("GetCameraLocation")));
                if (!c.invoke() || !c.result(cam_pos))
                {
                    return;
                }
            }
            {
                Call c(camera, m_functions.get(camera, STR("GetCameraRotation")));
                c.invoke();
                c.result(cam_rot);
            }
            {
                Call c(camera, m_functions.get(camera, STR("GetFOVAngle")));
                c.invoke();
                c.result(fov);
            }
            const float pitch = cam_rot.Pitch * 3.14159265f / 180.0f;
            const float yaw = cam_rot.Yaw * 3.14159265f / 180.0f;
            const Vec3 forward{std::cos(pitch) * std::cos(yaw), std::cos(pitch) * std::sin(yaw), std::sin(pitch)};
            const Vec3 right{-std::sin(yaw), std::cos(yaw), 0.0f};

            // Window and viewport.
            RECT client{};
            double scale = 1.0;
            const bool have_window = game_window(client, scale);
            int32_t vp[2]{0, 0};
            {
                Call c(controller, m_functions.get(controller, STR("GetViewportSize")));
                c.invoke();
                c.get(STR("SizeX"), vp[0]);
                c.get(STR("SizeY"), vp[1]);
            }

            bool in_mission = false;
            const std::string session = session_json(controller, in_mission);
            std::string map = map_name(controller);
            if (map != m_last_map || in_mission != m_last_in_mission)
            {
                if (m_last_in_mission && (!in_mission || map != m_last_map))
                {
                    m_send(std::format(R"({{"k":"drg_event","v":1,"seq":{},"t_us":{},"type":"mission_end","map":"{}"}})",
                                       next_seq(seq_ctx), m_now_us(), m_last_map));
                }
                if (in_mission)
                {
                    m_send(std::format(R"({{"k":"drg_event","v":1,"seq":{},"t_us":{},"type":"mission_start","map":"{}"}})",
                                       next_seq(seq_ctx), m_now_us(), map));
                }
                m_last_map = map;
                m_last_in_mission = in_mission;
            }

            // Enemies: hostile, alive, in front of the camera, within range.
            std::vector<Enemy> enemies{};
            for (const auto& [pawn, ref] : m_pawns)
            {
                Tracked& t = tracked(pawn);
                if (!t.hostile)
                {
                    continue;
                }
                update_health(pawn, t, next_seq, seq_ctx);
                if (!t.alive)
                {
                    continue;
                }
                Call bounds(pawn, m_functions.get(pawn, STR("GetActorBounds")));
                bounds.set(STR("bOnlyCollidingComponents"), true);
                Vec3 origin{}, extent{};
                if (!bounds.invoke() || !bounds.get(STR("Origin"), origin) || !bounds.get(STR("BoxExtent"), extent))
                {
                    continue;
                }
                const Vec3 d{origin.X - cam_pos.X, origin.Y - cam_pos.Y, origin.Z - cam_pos.Z};
                const float dist = std::sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
                if (!finite(dist) || dist > kMaxDistance || d.X * forward.X + d.Y * forward.Y + d.Z * forward.Z <= 0.0f)
                {
                    continue;
                }
                enemies.push_back({pawn, pawn->GetClassPrivate()->GetName(), origin, extent, dist});
            }
            std::sort(enemies.begin(), enemies.end(), [](const Enemy& a, const Enemy& b) { return a.dist < b.dist; });
            if (enemies.size() > kMaxEnemies)
            {
                enemies.resize(kMaxEnemies);
            }

            const float off_x = have_window ? static_cast<float>(client.left) : 0.0f;
            const float off_y = have_window ? static_cast<float>(client.top) : 0.0f;
            std::string list{};
            size_t count = 0;
            size_t rayed = 0;
            int64_t ray_us = 0;
            for (const Enemy& e : enemies)
            {
                Vec2 aim{};
                if (!project(controller, e.origin, aim))
                {
                    continue;
                }
                // Screen box from four view-aligned points (horizontal half-extent along the
                // camera's right vector, vertical half-extent along world Z). They lie at about
                // the depth of the centre, so close enemies do not blow the box up the way
                // world-box corners near or behind the camera plane do.
                // Half-width of the world box along the camera's right vector (its exact
                // screen-horizontal support); the diagonal overstated it by up to 41 %.
                const float half_w = std::abs(right.X) * e.extent.X + std::abs(right.Y) * e.extent.Y;
                const Vec3 points[4]{
                        {e.origin.X + right.X * half_w, e.origin.Y + right.Y * half_w, e.origin.Z},
                        {e.origin.X - right.X * half_w, e.origin.Y - right.Y * half_w, e.origin.Z},
                        {e.origin.X, e.origin.Y, e.origin.Z + e.extent.Z},
                        {e.origin.X, e.origin.Y, e.origin.Z - e.extent.Z}};
                float min_x = aim.X, min_y = aim.Y, max_x = aim.X, max_y = aim.Y;
                for (const Vec3& point : points)
                {
                    Vec2 s{};
                    if (project(controller, point, s))
                    {
                        min_x = std::min(min_x, s.X);
                        min_y = std::min(min_y, s.Y);
                        max_x = std::max(max_x, s.X);
                        max_y = std::max(max_y, s.Y);
                    }
                }
                // Skip enemies whose box lies completely outside the viewport.
                if (vp[0] > 0 && vp[1] > 0 && (max_x < 0 || max_y < 0 || min_x > vp[0] || min_y > vp[1]))
                {
                    continue;
                }
                // Clamp to the viewport: the box is for display and gaze matching on screen.
                if (vp[0] > 0 && vp[1] > 0)
                {
                    min_x = std::clamp(min_x, 0.0f, static_cast<float>(vp[0]));
                    max_x = std::clamp(max_x, 0.0f, static_cast<float>(vp[0]));
                    min_y = std::clamp(min_y, 0.0f, static_cast<float>(vp[1]));
                    max_y = std::clamp(max_y, 0.0f, static_cast<float>(vp[1]));
                }
                // Engine check, kept for comparison with the rays.
                Call los(controller, m_functions.get(controller, STR("LineOfSightTo")));
                los.set(STR("Other"), e.pawn);
                bool engine_los = false;
                los.invoke();
                los.result(engine_los);

                // Visibility rays for the nearest on-screen enemies.
                std::string rays_json{};
                bool visible = engine_los;
                if (rayed < kRayEnemies)
                {
                    const int64_t t0 = m_now_us();
                    const float side = half_w * kRayInsetSide;
                    const float up = e.extent.Z * kRayInsetHeight;
                    const Vec3 targets[5]{
                            e.origin,
                            {e.origin.X, e.origin.Y, e.origin.Z + up},
                            {e.origin.X, e.origin.Y, e.origin.Z - up},
                            {e.origin.X - right.X * side, e.origin.Y - right.Y * side, e.origin.Z},
                            {e.origin.X + right.X * side, e.origin.Y + right.Y * side, e.origin.Z}};
                    int free_count = 0, traced = 0;
                    float block_cm = 0.0f;
                    std::string blocker{};
                    std::string points{};
                    for (const Vec3& target : targets)
                    {
                        bool ok = false;
                        RayResult ray = trace(controller, cam_pos, target, e.pawn, ok);
                        Vec2 s{};
                        if (!ok || !project(controller, target, s))
                        {
                            continue;
                        }
                        ++traced;
                        free_count += ray.free ? 1 : 0;
                        if (!ray.free && (blocker.empty() || ray.hit_cm < block_cm))
                        {
                            block_cm = ray.hit_cm;
                            blocker = ray.blocker;
                        }
                        if (!points.empty())
                        {
                            points.push_back(',');
                        }
                        points += std::format("[{:.1f},{:.1f},{}]", s.X + off_x, s.Y + off_y, ray.free ? 1 : 0);
                    }
                    ray_us += m_now_us() - t0;
                    if (traced > 0)
                    {
                        ++rayed;
                        visible = free_count > 0;
                        rays_json = std::format(R"(,"vis":{:.2f},"rays":[{}])", static_cast<float>(free_count) / traced, points);
                        if (!blocker.empty())
                        {
                            rays_json += std::format(R"(,"block":"{}","block_m":{:.2f})", blocker, block_cm / 100.0f);
                        }
                    }
                }

                if (count++ > 0)
                {
                    list.push_back(',');
                }
                list += std::format(R"({{"id":"{}","cls":"{}","alive":true,"los":{},"los_ue":{},"dist":{:.1f},"aim":[{:.1f},{:.1f}],"rect":[{:.1f},{:.1f},{:.1f},{:.1f}]{}}})",
                                    enemy_id(e.pawn), narrow(e.cls), visible ? "true" : "false", engine_los ? "true" : "false", e.dist,
                                    aim.X + off_x, aim.Y + off_y, min_x + off_x, min_y + off_y,
                                    std::max(1.0f, max_x - min_x), std::max(1.0f, max_y - min_y), rays_json);
            }

            std::string frame = std::format(
                    R"({{"k":"drg_frame","v":1,"seq":{},"t_us":{},"ray_us":{},"win":{{"x":{},"y":{},"w":{},"h":{},"scale":{:.3f}}},"vp":[{},{}],"cam":{{"pos":[{:.1f},{:.1f},{:.1f}],"rot":[{:.3f},{:.3f},{:.3f}],"fov":{:.2f}}},"session":{},"pawns":{},"enemies":[{}]}})",
                    next_seq(seq_ctx), m_now_us(), ray_us,
                    have_window ? client.left : 0, have_window ? client.top : 0,
                    have_window ? client.right - client.left : vp[0], have_window ? client.bottom - client.top : vp[1], scale,
                    vp[0], vp[1], cam_pos.X, cam_pos.Y, cam_pos.Z, cam_rot.Pitch, cam_rot.Yaw, cam_rot.Roll, fov,
                    session, m_pawns.size(), list);
            m_last_frame_bytes = frame.size();
            m_send(frame);
        }
    };
} // namespace DrgGaze
