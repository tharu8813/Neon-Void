using System;
using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Player;

namespace NeonVoid.UI
{
    /// <summary>Read-only onboarding: no gameplay progression, rewards or persistent flags.</summary>
    public readonly struct OnboardingHint
    {
        public readonly string Title, Detail;
        public bool Visible => !string.IsNullOrEmpty(Title);

        private OnboardingHint(string title, string detail)
        {
            Title = title;
            Detail = detail;
        }

        public static OnboardingHint From(MissionFlowPhase? phase, AreaProgressPhase area,
            int purified, bool canExtract, bool enabled, bool covered, string interact)
        {
            if (!enabled || covered || !phase.HasValue) return default;
            switch (phase.Value)
            {
                case MissionFlowPhase.Hub:
                    return new OnboardingHint("01 / 디펜더 허브",
                        $"의뢰 터미널에 접근해 [{interact}]로 시작하세요. 성장·스킬 장착·플러그인 DB는 허브에서 이용합니다.");
                case MissionFlowPhase.Motherboard:
                    return new OnboardingHint("02 / 하드웨어 선택", purified > 0
                        ? "미정화 구역의 포털 위에 서서 진입하세요. 이미 정화한 구역은 다시 입장할 수 없습니다."
                        : "메인보드에서 난이도를 확인하고 원하는 구역 포털 위에 서세요. 처음에는 쉬운 구역을 추천합니다.");
                case MissionFlowPhase.InArea:
                    switch (area)
                    {
                        case AreaProgressPhase.Objectives:
                            return new OnboardingHint("03 / 소목표 완료",
                                "마우스로 조준하면 기본 공격은 자동 발사됩니다. 구역 목표를 모두 완료하면 보스가 열립니다.");
                        case AreaProgressPhase.Boss:
                            return new OnboardingHint("04 / 보스 격파",
                                "바닥의 공격 예고를 보고 범위 밖으로 이동하세요. 스킬은 마나와 재사용 대기시간을 확인하세요.");
                        case AreaProgressPhase.Purification:
                            return new OnboardingHint("05 / 정화",
                                "보스 격파 후 정화 콘솔 위에 서서 게이지를 채우세요. 저장이 승인되어야 정화가 확정됩니다.");
                        case AreaProgressPhase.Purified:
                            return canExtract ? new OnboardingHint("06 / 철수와 학습",
                                $"철수 패드 위에서 게이지를 채운 후 [{interact}] 또는 정산 화면으로 철수를 확정하세요. 신규 일반·레어 학습은 최대 2개입니다.")
                                : new OnboardingHint("06 / 정화 완료", "철수 가능 상태와 저장 안내를 확인하세요.");
                    }
                    break;
            }
            return default; // death/result/unknown states are owned by their existing screens
        }

        public static string MoveKeys(KeyBindingTable table)
        {
            if (table == null) return "WASD / 방향키";
            var entries = new List<string>();
            foreach (var slot in table.Slots)
                if (slot.IsRebindable && slot.ActionName == "Move" &&
                    !string.IsNullOrEmpty(slot.DisplayKey))
                    entries.Add(slot.Label + " " + slot.DisplayKey);
            return entries.Count == 0 ? "설정의 이동 키 확인" : string.Join(" · ", entries);
        }
    }

    /// <summary>What the player can do where they are standing, in one line.</summary>
    public readonly struct HudPrompt
    {
        /// <summary>What the thing is called. Empty when there is nothing in reach.</summary>
        public readonly string Subject;

        /// <summary>
        /// What happens, or why nothing does. A terminal that is not connected yet says so
        /// here rather than being left off the screen - a pillar the player walks up to and
        /// gets no answer from reads as a bug.
        /// </summary>
        public readonly string Detail;

        /// <summary>Whether acting on it does anything right now.</summary>
        public readonly bool Available;

        /// <summary>
        /// Whether this is something held rather than pressed. The 정화 콘솔, the 철수 패드 and
        /// the 메인보드 포털 are all held.
        /// <para>
        /// Its own field rather than a sentinel in <see cref="Progress"/>, because a struct's
        /// default has to mean "nothing in reach" - and a sentinel of -1 cannot be the default
        /// of a float, so <see cref="None"/> read as a dwell sitting at 0%.
        /// </para>
        /// </summary>
        public readonly bool IsDwell;

        /// <summary>0 to 1 while something is being held. Meaningless unless <see cref="IsDwell"/>.</summary>
        public readonly float Progress;

        public HudPrompt(string subject, string detail, bool available)
        {
            Subject = subject ?? string.Empty;
            Detail = detail ?? string.Empty;
            Available = available;
            IsDwell = false;
            Progress = 0f;
        }

        private HudPrompt(string subject, string detail, float progress)
        {
            Subject = subject ?? string.Empty;
            Detail = detail ?? string.Empty;
            Available = true;
            IsDwell = true;
            Progress = HudSnapshot.Clamp01(progress);
        }

        /// <summary>Nothing is in reach.</summary>
        public static HudPrompt None => default;

        public bool HasSubject => !string.IsNullOrEmpty(Subject);

        /// <summary>
        /// A prompt for something the player holds rather than presses, with how far along
        /// they are.
        /// </summary>
        public static HudPrompt Holding(string subject, string detail, float progress) =>
            new HudPrompt(subject, detail, progress);

        /// <summary>A prompt for something that is there and does nothing yet, and says why.</summary>
        public static HudPrompt Unavailable(string subject, string why) =>
            new HudPrompt(subject, why, false);

        public override string ToString() =>
            HasSubject ? $"{Subject}: {Detail}" : "nothing in reach";
    }
}
