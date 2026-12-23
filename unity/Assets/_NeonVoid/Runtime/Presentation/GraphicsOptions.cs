using System;
using UnityEngine;

namespace NeonVoid.Presentation
{
    [Serializable]
    public sealed class GraphicsOptions
    {
        public const int Schema = 2;
        public int schema = Schema;
        // 0: keep current display; 1: windowed; 2: borderless.
        public int displayMode;
        // 0: current/desktop; 1: 1280x720; 2: 1600x900; 3: 1920x1080; 4: 2560x1440.
        public int resolution;
        // 0/30/60/120/144/240; 0 means uncapped.
        public int fps = 60;
        public bool vsync = true;
        // 0/1/2: low/medium/high, applies to Unity quality and optional presentation.
        public int quality = 2;
        public int effects = 2;
        public bool damageNumbers = true;
        public bool reducedMotion;
        public bool largeText;
        public bool highContrast;
        public string checksum = "";

        public GraphicsOptions Copy() => (GraphicsOptions)MemberwiseClone();

        public bool Valid =>
            schema == Schema && displayMode >= 0 && displayMode <= 2 &&
            resolution >= 0 && resolution <= 4 && (displayMode != 0 || resolution == 0) &&
            (fps == 0 || fps == 30 || fps == 60 || fps == 120 || fps == 144 || fps == 240) &&
            quality >= 0 && quality <= 2 && effects >= 0 && effects <= 2;

        public bool SameDisplay(GraphicsOptions other) =>
            other != null && displayMode == other.displayMode && resolution == other.resolution;

        public static Vector2Int Size(int preset, int width, int height)
        {
            switch(preset)
            {
                case 1:return new Vector2Int(1280,720);
                case 2:return new Vector2Int(1600,900);
                case 3:return new Vector2Int(1920,1080);
                case 4:return new Vector2Int(2560,1440);
                default:return new Vector2Int(width,height);
            }
        }
    }

    /// <summary>Presentation preferences only; never alters logic ticks, hitboxes or mandatory warnings.</summary>
    public static class PresentationOptions
    {
        private static GraphicsOptions _current = new GraphicsOptions();
        public static bool DamageNumbers => _current.damageNumbers;
        public static bool ReducedMotion => _current.reducedMotion;
        public static bool Trails => _current.effects > 0 && !ReducedMotion;
        public static bool HitRings => _current.effects > 0 && !ReducedMotion;
        public static bool LargeText => _current.largeText;
        public static bool HighContrast => _current.highContrast;
        public static float DamageNumberRise => ReducedMotion ? 0f : 40f;
        /// <summary>Bloom, vignette and colour grading. The lowest effect level turns them off.</summary>
        public static bool PostProcessing => _current.effects > 0;
        /// <summary>0..1 share of decorative particles. Warnings and hit volumes never depend on it.</summary>
        public static float ParticleDensity => ReducedMotion || _current.effects == 0 ? 0f :
            _current.effects == 1 ? 0.5f : 1f;
        public static bool Landmarks => _current.quality > 0;
        public static int BurstLimit => ReducedMotion ? 8 : _current.effects == 0 ? 8 : _current.effects == 1 ? 16 : 24;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _current = new GraphicsOptions();

        public static void Apply(GraphicsOptions options)
        {
            if (options == null || !options.Valid) throw new ArgumentException("Invalid graphics preferences.");
            _current = options.Copy();
        }

        public static void ApplyEngine(GraphicsOptions options, bool display)
        {
            Apply(options);
            // Do not resize the Unity editor or change its project quality settings.
            if (Application.isEditor) return;
            string desired = options.quality == 0 ? "Low" : options.quality == 1 ? "Medium" : "High";
            string[] names=QualitySettings.names;
            int index=Array.IndexOf(names,desired);
            if(index>=0 && QualitySettings.GetQualityLevel()!=index) QualitySettings.SetQualityLevel(index,true);
            QualitySettings.vSyncCount=options.vsync?1:0;
            Application.targetFrameRate=options.fps==0?-1:options.fps;
            if(!display || options.displayMode==0) return;
            var desktop=Screen.currentResolution;
            var size=GraphicsOptions.Size(options.resolution,desktop.width,desktop.height);
            float fit=Mathf.Min(1f,Mathf.Min(desktop.width/(float)Mathf.Max(1,size.x),
                desktop.height/(float)Mathf.Max(1,size.y)));
            Screen.SetResolution(Mathf.Max(1,Mathf.RoundToInt(size.x*fit)),
                Mathf.Max(1,Mathf.RoundToInt(size.y*fit)),
                options.displayMode==1?FullScreenMode.Windowed:FullScreenMode.FullScreenWindow);
        }
    }
}
