using NeonVoid.Missions;

namespace NeonVoid.UI
{
    /// <summary>
    /// Player-facing words for a hardware and its conditions. The enum names stay in logs;
    /// every screen reads from here so the portal, the prompt and the board cannot disagree.
    /// </summary>
    public static class AreaConditionText
    {
        public static string Hardware(HardwareId hardware) => hardware.ToString().ToUpperInvariant();

        public static string Difficulty(HardwareDifficulty difficulty) => difficulty switch
        {
            HardwareDifficulty.Easy => "쉬움",
            HardwareDifficulty.Hard => "어려움",
            _ => "보통",
        };

        public static string Environment(EnvironmentKind environment, int mutationLevel) => environment switch
        {
            EnvironmentKind.Mutation => $"변이발생 Lv.{mutationLevel}",
            EnvironmentKind.StackOverflow => "스택오버플로우",
            EnvironmentKind.TunnelInfection => "터널감염",
            EnvironmentKind.Spread => "확산",
            EnvironmentKind.InitialState => "초기상태",
            _ => "이상없음",
        };

        public static string Line(in AreaConditions conditions) =>
            Line(conditions.Difficulty, conditions.Environment, conditions.MutationLevel);

        public static string Line(HardwareDifficulty difficulty, EnvironmentKind environment, int mutationLevel) =>
            $"{Difficulty(difficulty)} · {Environment(environment, mutationLevel)}";
    }
}
