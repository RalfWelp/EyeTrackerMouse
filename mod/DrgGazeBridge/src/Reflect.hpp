// Small helpers to call Unreal functions through reflection (ProcessEvent) with
// named parameters, so the mod does not depend on hand-written parameter layouts.
#pragma once

#include <cstdint>
#include <cstring>
#include <string>
#include <unordered_map>
#include <utility>
#include <vector>

#include <Unreal/CoreUObject/UObject/Class.hpp>
#include <Unreal/CoreUObject/UObject/UnrealType.hpp>
#include <Unreal/NameTypes.hpp>
#include <Unreal/UObject.hpp>

namespace DrgGaze
{
    using namespace RC;
    using namespace RC::Unreal;

    // UE 4.27 math types (floats).
    struct Vec3
    {
        float X, Y, Z;
    };
    struct Rot3
    {
        float Pitch, Yaw, Roll;
    };
    struct Vec2
    {
        float X, Y;
    };

    // Resolves functions per class (Blueprint overrides differ between classes) and caches them.
    class FunctionCache
    {
      public:
        auto get(UObject* object, const CharType* name) -> UFunction*
        {
            if (!object)
            {
                return nullptr;
            }
            UClass* cls = object->GetClassPrivate();
            auto key = std::make_pair(static_cast<void*>(cls), StringType(name));
            auto it = m_cache.find(key);
            if (it != m_cache.end())
            {
                return it->second;
            }
            UFunction* fn = object->GetFunctionByNameInChain(name);
            m_cache.emplace(std::move(key), fn);
            return fn;
        }

        auto clear() -> void
        {
            m_cache.clear();
        }

      private:
        struct KeyHash
        {
            auto operator()(const std::pair<void*, StringType>& k) const -> size_t
            {
                return std::hash<void*>{}(k.first) ^ (std::hash<StringType>{}(k.second) << 1);
            }
        };
        std::unordered_map<std::pair<void*, StringType>, UFunction*, KeyHash> m_cache{};
    };

    // One call: a zeroed parameter buffer, named setters/getters, then invoke().
    class Call
    {
      public:
        Call(UObject* object, UFunction* function) : m_object(object), m_function(function)
        {
            if (m_function)
            {
                m_params.assign(m_function->GetParmsSize(), 0);
            }
        }

        [[nodiscard]] auto valid() const -> bool
        {
            return m_object && m_function;
        }

        template <typename T>
        auto set(const CharType* name, const T& value) -> Call&
        {
            if (FProperty* p = find(name); p && p->GetOffset_Internal() + sizeof(T) <= m_params.size())
            {
                std::memcpy(m_params.data() + p->GetOffset_Internal(), &value, sizeof(T));
            }
            return *this;
        }

        template <typename T>
        auto get(const CharType* name, T& out) const -> bool
        {
            FProperty* p = find(name);
            if (!p || p->GetOffset_Internal() + sizeof(T) > m_params.size())
            {
                return false;
            }
            std::memcpy(&out, m_params.data() + p->GetOffset_Internal(), sizeof(T));
            return true;
        }

        template <typename T>
        auto result(T& out) const -> bool
        {
            FProperty* p = m_function ? m_function->GetReturnProperty() : nullptr;
            if (!p || p->GetOffset_Internal() + sizeof(T) > m_params.size())
            {
                return false;
            }
            std::memcpy(&out, m_params.data() + p->GetOffset_Internal(), sizeof(T));
            return true;
        }

        // Raw parameter memory, for struct parameters read field by field (see field_offset).
        [[nodiscard]] auto data() const -> const uint8_t*
        {
            return m_params.data();
        }

        [[nodiscard]] auto size() const -> size_t
        {
            return m_params.size();
        }

        // Offset of a parameter in the buffer, -1 if the function has none of that name.
        [[nodiscard]] auto offset(const CharType* name) const -> int32_t
        {
            FProperty* p = find(name);
            return p ? p->GetOffset_Internal() : -1;
        }

        // Offset of a field inside a struct parameter, -1 if not found.
        [[nodiscard]] auto field_offset(const CharType* param, const CharType* field) const -> int32_t
        {
            auto* sp = CastField<FStructProperty>(find(param));
            UScriptStruct* s = sp ? sp->GetStruct().Get() : nullptr;
            FProperty* f = s ? s->FindProperty(FName(field, FNAME_Find)) : nullptr;
            return f ? f->GetOffset_Internal() : -1;
        }

        auto invoke() -> bool
        {
            if (!valid())
            {
                return false;
            }
            m_object->ProcessEvent(m_function, m_params.empty() ? nullptr : m_params.data());
            return true;
        }

      private:
        auto find(const CharType* name) const -> FProperty*
        {
            return m_function ? m_function->FindProperty(FName(name, FNAME_Find)) : nullptr;
        }

        UObject* m_object;
        UFunction* m_function;
        std::vector<uint8_t> m_params{};
    };
} // namespace DrgGaze
