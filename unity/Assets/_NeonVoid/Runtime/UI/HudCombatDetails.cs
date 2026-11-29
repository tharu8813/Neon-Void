using System;
using NeonVoid.Combat;
using NeonVoid.Combat.Skills;
using NeonVoid.Combat.Status;
using NeonVoid.Missions;
using NeonVoid.Player;
using NeonVoid.Plugins;
using NeonVoid.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>Secondary, noninteractive combat information. Reads state without spending resources.</summary>
    public sealed class HudCombatDetails
    {
        private VisualElement _root, _mission, _statuses;
        private Label _level, _plugins, _dash;
        private ProgressBar _xp, _dashBar;
        private readonly Label[] _names = new Label[3], _states = new Label[3];
        private readonly VisualElement[] _slots = new VisualElement[3];
        private static readonly StatusEffectId[] Order =
        {
            StatusEffectId.Stun, StatusEffectId.Root, StatusEffectId.Silence,
            StatusEffectId.Malfunction, StatusEffectId.Slow, StatusEffectId.IntegrityAttack,
            StatusEffectId.Dismantle, StatusEffectId.FirewallBreach, StatusEffectId.Weaken,
            StatusEffectId.AttackSpeedDown, StatusEffectId.Invulnerable, StatusEffectId.Empower,
            StatusEffectId.Haste, StatusEffectId.ProjectileSpeedUp, StatusEffectId.AttackSpeedUp,
            StatusEffectId.SkillHaste, StatusEffectId.Regeneration, StatusEffectId.Pierce
        };
        private readonly Label[] _chips = new Label[Order.Length];
        private CombatActor _actor;
        private PlayerSimulationDriver _driver;
        private PluginProcDirector _procs;

        private void Bind(VisualElement root)
        {
            if (_root == root) return;
            _root = root;
            _mission = root.Q("missionPanel");
            _level = root.Q<Label>("missionLevel");
            _plugins = root.Q<Label>("pluginCount");
            _xp = root.Q<ProgressBar>("missionXp");
            _dash = root.Q<Label>("dashState");
            _dashBar = root.Q<ProgressBar>("dashBar");
            _statuses = root.Q("statusList");
            for (int i=0;i<3;i++)
            {
                _names[i]=root.Q<Label>("skillName"+i);
                _states[i]=root.Q<Label>("skillState"+i);
                _slots[i]=root.Q("skillSlot"+i);
            }
            if (_statuses != null)
            {
                _statuses.Clear();
                for(int i=0;i<Order.Length;i++)
                {
                    var chip=new Label {pickingMode=PickingMode.Ignore};
                    chip.AddToClassList("combat-status-chip");
                    chip.EnableInClassList("combat-status-chip--negative",(int)Order[i]>=20);
                    chip.EnableInClassList("combat-status-chip--control",StatusCatalog.IsControlEffect(Order[i]));
                    _statuses.Add(chip);
                    _chips[i]=chip;
                    Visible(chip,false);
                }
            }
            foreach(string name in new[]{"vitalsPanel","actionPanel","missionPanel","areaPanel","bossPanel","promptPanel"})
                IgnorePicking(root.Q(name));
        }

        private static void IgnorePicking(VisualElement element)
        {
            if(element==null) return;
            element.pickingMode=PickingMode.Ignore;
            foreach(var child in element.Children()) IgnorePicking(child);
        }

        private static void Text(Label label,string value)
        {
            if(label!=null && label.text!=value) label.text=value;
        }

        private static void Visible(VisualElement element,bool visible)
        {
            if(element!=null) element.EnableInClassList("hidden",!visible);
        }

        public void Draw(VisualElement root, CombatActor actor, PlayerSkillCaster caster,
            MissionRunState run, string dashKey)
        {
            if(root==null) return;
            Bind(root);
            if(_actor!=actor)
            {
                _actor=actor;
                _driver=actor!=null?actor.GetComponent<PlayerSimulationDriver>():null;
                _procs=actor!=null?actor.GetComponent<PluginProcDirector>():null;
            }
            for(int i=0;i<3;i++)
            {
                SkillDefinition skill=actor!=null && actor.Skills!=null?actor.Skills.SlotAt(i):default;
                var asset=caster!=null?caster.SlotAsset(i):null;
                string name=skill.IsEmpty?"미장착":
                    asset!=null && asset.Definition.SkillId==skill.SkillId?asset.DisplayName:"스킬 "+skill.SkillId;
                Text(_names[i],name);
                string state=SkillState(actor,i);
                Text(_states[i],state);
                if(_slots[i]!=null)
                {
                    _slots[i].EnableInClassList("skill--ready",state=="준비");
                    _slots[i].EnableInClassList("combat-skill-blocked",state!="준비" && !skill.IsEmpty);
                }
            }

            int remaining=_driver!=null?_driver.State.DashCooldownTicksRemaining:0;
            int total=_driver!=null?_driver.DashCooldownTotalTicks:0;
            string dashState=_driver==null?"미연결":actor==null||!actor.IsAlive?"사망":
                actor.Status.Has(StatusEffectId.Stun)?"정지":actor.Status.Has(StatusEffectId.Root)?"속박":
                _driver.IsDashing?"이동 중":remaining>0?Seconds(remaining)+"초":"준비";
            Text(_dash,"대시 ["+dashKey+"] · "+dashState);
            if(_dashBar!=null) _dashBar.value=_driver==null?0f:total>0?Mathf.Clamp01(1f-remaining/(float)total):1f;

            bool running=run!=null && run.IsRunning;
            Visible(_mission,running);
            if(running)
            {
                int level=run.MissionLevel;
                long need=run.MissionLevels.XpToAdvanceFrom(level);
                long into=run.MissionLevels.XpIntoLevel(level,run.MissionXp);
                bool capped=level>=LevelCurve.MaxSupportedLevel;
                Text(_level,"Lv. "+level);
                if(_xp!=null)
                {
                    _xp.value=capped?1f:Mathf.Clamp01((float)((double)into/need));
                    _xp.title=capped?"XP "+run.MissionXp:into+" / "+need+" XP";
                }
                var loadout=_procs!=null?_procs.Loadout:null;
                Text(_plugins,loadout==null?"플러그인 —":
                    "플러그인 "+loadout.Count+" · 비활성 "+loadout.Suppressed.Count);
            }

            for(int i=0;i<Order.Length;i++)
            {
                var chip=_chips[i];
                if(chip==null) continue;
                int stacks=0, longest=0;
                if(actor!=null && actor.Status!=null)
                {
                    foreach(var instance in actor.Status.Instances)
                        if(instance.Id==Order[i])
                        {
                            stacks=(int)Math.Min(int.MaxValue,(long)stacks+Math.Max(0,instance.Stacks));
                            longest=Math.Max(longest,instance.RemainingTicks);
                        }
                }
                Visible(chip,stacks>0);
                if(stacks>0)
                    Text(chip,StatusName(Order[i])+(stacks>1?" ×"+stacks:"")+" "+Seconds(longest)+"초");
            }
        }

        private static string Seconds(int ticks) => (Math.Max(0,ticks)/60f).ToString("0.0",
            System.Globalization.CultureInfo.InvariantCulture);

        public static string SkillState(CombatActor actor,int index)
        {
            if(actor==null || actor.Skills==null) return "미장착";
            SkillDefinition skill=actor.Skills.SlotAt(index);
            if(skill.IsEmpty) return "미장착";
            if(!actor.IsAlive) return "사망";
            switch(SkillGate.FromStatus(actor.Status).Evaluate(skill.IsMovementSkill))
            {
                case SkillCastRejection.Stunned:return "정지";
                case SkillCastRejection.Silenced:return "제한";
                case SkillCastRejection.Rooted:return "속박";
            }
            int ticks=actor.Skills.CooldownRemaining(index);
            if(ticks>0) return Seconds(ticks)+"초";
            if(!actor.Mana.CanAfford(skill.ManaCost)) return "마나 부족";
            return "준비";
        }

        internal static string StatusName(StatusEffectId id)
        {
            switch(id)
            {
                case StatusEffectId.Stun:return "정지";
                case StatusEffectId.Root:return "속박";
                case StatusEffectId.Silence:return "제한";
                case StatusEffectId.Malfunction:return "기능고장";
                case StatusEffectId.Slow:return "구속";
                case StatusEffectId.IntegrityAttack:return "무결성 공격";
                case StatusEffectId.Dismantle:return "해체";
                case StatusEffectId.FirewallBreach:return "방화벽 차단";
                case StatusEffectId.Weaken:return "나약함";
                case StatusEffectId.AttackSpeedDown:return "발사속도 감소";
                case StatusEffectId.Invulnerable:return "무적";
                case StatusEffectId.Empower:return "강화";
                case StatusEffectId.Haste:return "이동속도 증가";
                case StatusEffectId.ProjectileSpeedUp:return "탄환속도 증가";
                case StatusEffectId.AttackSpeedUp:return "발사속도 증가";
                case StatusEffectId.SkillHaste:return "스킬 가속";
                case StatusEffectId.Regeneration:return "재생";
                case StatusEffectId.Pierce:return "관통";
                default:return id.ToString();
            }
        }
    }
}
