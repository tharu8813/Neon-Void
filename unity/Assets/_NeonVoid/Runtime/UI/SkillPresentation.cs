using System;
using System.Collections.Generic;
using System.Globalization;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using UnityEngine;

namespace NeonVoid.UI
{
    /// <summary>Read-only skill descriptions. Uses the same damage and cooldown math as casting.</summary>
    public static class SkillPresentation
    {
        private static string N(float n) => n.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Time(int ticks) => N(ticks / 60f) + "초";

        public static string RoleName(SkillEffectKind kind) => kind switch
        {
            SkillEffectKind.ConeDamage => "광역 공격",
            SkillEffectKind.PersistentField => "지속 공격",
            SkillEffectKind.SingleTarget => "단일 공격",
            SkillEffectKind.Teleport => "이동",
            SkillEffectKind.SelfHeal => "회복",
            SkillEffectKind.SelfShield => "보호막",
            SkillEffectKind.CleanseControl => "제어 해제",
            _ => "기타",
        };

        public static bool Matches(SkillAsset asset, string query, int category)
        {
            if (asset == null) return false;
            var kind = asset.Shape.Kind;
            bool match = category switch
            {
                0 => true,
                1 => kind == SkillEffectKind.ConeDamage || kind == SkillEffectKind.PersistentField ||
                    kind == SkillEffectKind.SingleTarget,
                2 => asset.Definition.IsMovementSkill,
                3 => kind == SkillEffectKind.SelfHeal || kind == SkillEffectKind.SelfShield ||
                    kind == SkillEffectKind.CleanseControl,
                _ => false,
            };
            if (!match) return false;
            query = (query ?? "").Trim();
            return query.Length == 0 || asset.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                asset.DocumentKey.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                RoleName(kind).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string Summary(SkillAsset asset, in CombatStats stats)
        {
            if (asset == null) return "";
            var d = asset.Definition;
            int cd = CooldownMath.EffectiveCooldownTicks(d.BaseCooldownTicks, stats.SkillHaste);
            return $"{RoleName(asset.Shape.Kind)} · MP {N(d.ManaCost)} · {Time(cd)}";
        }

        public static IReadOnlyList<string> Describe(SkillAsset asset, in CombatStats stats)
        {
            if (asset == null) return Array.Empty<string>();
            var d = asset.Definition;
            var s = asset.Shape;
            var rows = new List<string>();
            int cd = CooldownMath.EffectiveCooldownTicks(d.BaseCooldownTicks, stats.SkillHaste);
            rows.Add($"MP {N(d.ManaCost)} · 쿨타임 {Time(cd)} (기본 {Time(d.BaseCooldownTicks)})");
            switch (s.Kind)
            {
                case SkillEffectKind.ConeDamage:
                    rows.Add($"부채꼴 · 반경 {N(s.RadiusUnits)} 유닛 · 전체 각도 {N(s.ConeHalfAngleDegrees * 2f)}°");
                    break;
                case SkillEffectKind.PersistentField:
                    rows.Add($"설치형 장판 · 반경 {N(s.RadiusUnits)} 유닛 · 지속 {Time(s.Field.DurationTicks)}");
                    rows.Add($"피해 간격 {Time(s.Field.TickIntervalTicks)} · 최대 {s.Field.DamageEventCount()}회");
                    break;
                case SkillEffectKind.SingleTarget:
                    rows.Add($"가장 가까운 적 1명 · 탐색 반경 {N(s.RadiusUnits)} 유닛");
                    break;
                case SkillEffectKind.Teleport:
                    rows.Add($"이동 스킬 · 최대 {N(s.TeleportMaxDistanceUnits)} 유닛 · 장애물에 따라 단축");
                    break;
                case SkillEffectKind.SelfHeal:
                    rows.Add("자신 회복 · 잃은 체력까지만 회복");
                    break;
                case SkillEffectKind.SelfShield:
                    rows.Add($"자신 보호막 · 지속 {Time(s.Field.DurationTicks)}");
                    break;
                case SkillEffectKind.CleanseControl:
                    var names = new List<string>();
                    if (s.CleansedEffects != null)
                        foreach (var id in s.CleansedEffects) names.Add(HudCombatDetails.StatusName(id));
                    rows.Add("자신 제어 해제 · " + string.Join(", ", names));
                    rows.Add("정지·제한 중에는 시전 불가");
                    break;
            }
            bool damage = s.Kind == SkillEffectKind.ConeDamage ||
                s.Kind == SkillEffectKind.SingleTarget || s.Kind == SkillEffectKind.PersistentField;
            bool heal = s.Kind == SkillEffectKind.SelfHeal;
            bool shield = s.Kind == SkillEffectKind.SelfShield;
            if (damage || heal || shield)
            {
                string type = d.Damage.Type == DamageType.Physical ? "물리" :
                    d.Damage.Type == DamageType.Magic ? "마법" : "고정";
                string label = heal ? "회복량 상한" : shield ? "보호막 부여량" :
                    type + (s.Kind == SkillEffectKind.PersistentField ? " 피해/회" : " 피해");
                float raw = DamageMath.RawDamage(d.Damage, stats, critRolled: false);
                rows.Add($"{label} {N(raw)}" + (damage ? " (방어·보호막 적용 전, 비치명타)" : ""));
                rows.Add($"기본 {N(d.Damage.Flat)} + AD {N(d.Damage.AdRatio * 100f)}% + AP {N(d.Damage.ApRatio * 100f)}%");
                if (damage && d.Damage.CanCrit) rows.Add("치명타 가능");
            }
            if (asset.AppliedStatus.Applies)
            {
                var effect = asset.AppliedStatus;
                rows.Add($"적용: {HudCombatDetails.StatusName(effect.Id)} · 강도 {N(effect.Magnitude)} (데이터값) · " +
                    (effect.DurationTicksOverride > 0 ? Time(effect.DurationTicksOverride) : "기본 지속 시간") +
                    " · 대상 상태에 따라 달라질 수 있음");
            }
            return rows;
        }

        // Geometry in normalized XZ projected onto a top-down card, not a physical query.
        // Cone is a filled sector facing upward. Other spatial skills use a search/maximum ring.
        public static Vector2[] Outline(in SkillShape shape)
        {
            const int segments = 48;
            bool cone = shape.Kind == SkillEffectKind.ConeDamage;
            bool ranged = cone || shape.Kind == SkillEffectKind.PersistentField ||
                shape.Kind == SkillEffectKind.SingleTarget || shape.Kind == SkillEffectKind.Teleport;
            if (!ranged) return Array.Empty<Vector2>();
            float half = cone ? Mathf.Clamp(shape.ConeHalfAngleDegrees, 0f, 180f) : 180f;
            bool sector = cone && half < 180f;
            var points = new Vector2[segments + (sector ? 2 : 0)];
            int offset = sector ? 1 : 0;
            float step = 2f * half / (sector ? segments : segments - 1);
            for (int i = 0; i < points.Length - offset; i++)
            {
                float a = (-half + i * step) * Mathf.Deg2Rad;
                points[i + offset] = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            }
            return points;
        }
    }
}
