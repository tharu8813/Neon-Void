using System.Collections.Generic;
using System.Globalization;
using NeonVoid.Combat.Stats;
using UnityEngine;

namespace NeonVoid.Plugins
{
    /// <summary>Read-only preview of authored or carried data, using the same level function as grant.</summary>
    public readonly struct RewardCardPreview
    {
        public readonly PluginDefinition Current;
        public readonly PluginDefinition Next;
        public readonly bool Owned;
        public readonly bool Suppressed;
        public readonly bool AtCap;

        private RewardCardPreview(PluginDefinition current, PluginDefinition next, bool owned, bool suppressed)
        {
            Current=current; Next=next; Owned=owned; Suppressed=suppressed;
            AtCap=owned && !PluginLevels.CanLevel(current.ProposalId,current.Level);
        }

        public static RewardCardPreview For(RewardCard card, PluginLoadout loadout)
        {
            if(card.IsEmpty) return default;
            if(loadout!=null)
            {
                foreach(var item in loadout.Carried)
                    if(item.ProposalId==card.Definition.ProposalId)
                        return new RewardCardPreview(item,PluginLevels.LevelledUp(item),true,false);
                foreach(var item in loadout.Suppressed)
                    if(item.ProposalId==card.Definition.ProposalId)
                        return new RewardCardPreview(item,PluginLevels.LevelledUp(item),true,true);
            }
            return new RewardCardPreview(default,PluginLevels.At(card.Definition,
                PluginLevels.Clamp(card.Definition.ProposalId,card.Definition.Level)),false,false);
        }

        public string LevelText => Owned
            ? $"Lv.{PluginLevels.Clamp(Current.ProposalId,Current.Level)} → Lv.{Next.Level} / {PluginLevels.MaxLevelFor(Next.ProposalId)}"
            : $"신규 획득 · Lv.{Next.Level} / {PluginLevels.MaxLevelFor(Next.ProposalId)}";

        // Compare only actual authored fields. No estimated final damage, new roll, or stat mutation.
        public List<string> Lines()
        {
            var rows=new List<string>();
            bool compare=Owned;
            void Value(string label,float a,float b,bool percent=false)
            {
                if(a==0f && b==0f) return;
                string Format(float x) => (percent?x*100f:x).ToString("0.##",CultureInfo.InvariantCulture)+(percent?"%":"");
                rows.Add(label+"  "+(compare?Format(a)+" → ":"")+Format(b));
            }
            Value("이동속도",Current.Passive.MoveSpeedFraction,Next.Passive.MoveSpeedFraction,true);
            Value("공격속도",Current.Passive.AttackSpeedFraction,Next.Passive.AttackSpeedFraction,true);
            Value("탄환속도",Current.Passive.ProjectileSpeedFraction,Next.Passive.ProjectileSpeedFraction,true);
            Value("탄환 크기",Current.Passive.ProjectileSizeFraction,Next.Passive.ProjectileSizeFraction,true);
            if(Next.Passive.RandomStatCount>0)
            {
                rows.Add("무작위 능력치 "+Next.Passive.RandomStatCount+"종 · 획득 시 결정");
                Value("각 능력치",Current.Passive.RandomStatFraction,Next.Passive.RandomStatFraction,true);
            }
            var mods=Next.Passive.StatModifiers;
            var old=Current.Passive.StatModifiers;
            if(mods!=null)
                for(int i=0;i<mods.Length;i++)
                {
                    var m=mods[i];
                    var prior=old!=null && i<old.Length?old[i]:default;
                    Value(StatName(m.Stat)+"",prior.Flat,m.Flat);
                    Value(StatName(m.Stat)+"",prior.FractionOfBase,m.FractionOfBase,true);
                }
            string prefix=Next.Effect==PluginEffectKind.HealOwner?"회복":"피해";
            Value(prefix+" 기본값",Current.Damage.Flat,Next.Damage.Flat);
            Value(prefix+" AD 계수",Current.Damage.AdRatio,Next.Damage.AdRatio,true);
            Value(prefix+" AP 계수",Current.Damage.ApRatio,Next.Damage.ApRatio,true);
            Value("보호막 수치",Current.Shield.Amount,Next.Shield.Amount);
            // Speed effects author a fraction, defence and stack effects a plain amount.
            Value("효과 강도",Current.StatusMagnitude,Next.StatusMagnitude,Mathf.Abs(Next.StatusMagnitude)<1f);
            Value("범위",Current.RadiusUnits,Next.RadiusUnits);
            Value("추가 탄환 수",Current.Firing.ExtraShotsPerVolley,Next.Firing.ExtraShotsPerVolley);
            Value("기본 발사체 수",Current.Firing.MainShotCount,Next.Firing.MainShotCount);
            Value("추가 연사 수",Current.Firing.BurstShots,Next.Firing.BurstShots);
            if(rows.Count==0) rows.Add("이 효과의 별도 수치 비교 없음");
            return rows;
        }

        private static string StatName(ModifiedStat stat)
        {
            switch(stat)
            {
                case ModifiedStat.AttackDamage:return "AD";
                case ModifiedStat.AbilityPower:return "AP";
                case ModifiedStat.PhysicalArmor:return "물리 방어";
                case ModifiedStat.MagicResistance:return "마법 저항";
                case ModifiedStat.PhysicalPenPercent:return "물리 관통";
                case ModifiedStat.MagicPenPercent:return "마법 관통";
                case ModifiedStat.SkillHaste:return "스킬 가속";
                case ModifiedStat.TenacityPercent:return "강인함";
                case ModifiedStat.OmnivampPercent:return "흡혈";
                case ModifiedStat.CritChancePercent:return "치명타 확률";
                case ModifiedStat.LowHealthDamageBonusPercent:return "저체력 대상 피해";
                default:return stat.ToString();
            }
        }
    }
}
