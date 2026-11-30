using UnityEngine.SceneManagement;

namespace NeonVoid.UI
{
    /// <summary>The two scenes the title flow moves between, by name, and whether each can be loaded.</summary>
    public static class TitleScenes
    {
        public const string Title = "Title";
        public const string Loop = "Prototype_Loop";

        public const string TitlePath = "Assets/_NeonVoid/Scenes/Title.unity";
        public const string LoopPath = "Assets/_NeonVoid/Scenes/Prototype_Loop.unity";

        /// <summary>
        /// Whether the scene is in the build list. LoadScene by name fails with an error log
        /// otherwise, which would leave the title with a button that silently does nothing.
        /// </summary>
        public static bool CanLoad(string sceneName)
        {
            string path = sceneName == Title ? TitlePath : sceneName == Loop ? LoopPath : null;
            return path != null && SceneUtility.GetBuildIndexByScenePath(path) >= 0;
        }
    }
}
