using System.Collections.Generic;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Definições do jogador (guardadas em PlayerPrefs) e a sua aplicação:
    /// áudio (geral, música, efeitos), ecrã (resolução, modo), qualidade gráfica, VSync e painel das FSM.
    /// São aplicadas ao arrancar e sempre que mudam no menu de Definições.
    /// </summary>
    public static class GameSettings
    {
        private const string P = "veil_set_";

        public static float MasterVolume { get; private set; } = 0.9f;
        public static float MusicVolume { get; private set; } = 0.55f;
        public static float SfxVolume { get; private set; } = 0.85f;
        public static bool VSync { get; private set; } = true;
        public static bool ShowFsmPanel { get; private set; } = true;

        private static bool _loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadAndApply()
        {
            _loaded = false;
            Load();
            ApplyAudio();
            if (PlayerPrefs.HasKey(P + "quality")) QualitySettings.SetQualityLevel(Mathf.Clamp(PlayerPrefs.GetInt(P + "quality"), 0, QualitySettings.names.Length - 1), true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (PlayerPrefs.HasKey(P + "resW") && !Application.isEditor)
                Screen.SetResolution(PlayerPrefs.GetInt(P + "resW"), PlayerPrefs.GetInt(P + "resH"),
                    PlayerPrefs.GetInt(P + "full", 1) == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            MasterVolume = PlayerPrefs.GetFloat(P + "master", 0.9f);
            MusicVolume = PlayerPrefs.GetFloat(P + "music", 0.55f);
            SfxVolume = PlayerPrefs.GetFloat(P + "sfx", 0.85f);
            VSync = PlayerPrefs.GetInt(P + "vsync", 1) == 1;
            ShowFsmPanel = PlayerPrefs.GetInt(P + "fsm", 1) == 1;
        }

        // ------------------------------------------------------------------ Áudio
        public static void SetMaster(float v) { MasterVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(P + "master", MasterVolume); ApplyAudio(); }
        public static void SetMusic(float v) { MusicVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(P + "music", MusicVolume); ApplyAudio(); }
        public static void SetSfx(float v) { SfxVolume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(P + "sfx", SfxVolume); ApplyAudio(); }

        private static void ApplyAudio()
        {
            AudioListener.volume = MasterVolume;
            Sfx.Volume = SfxVolume;
            Music.Volume = MusicVolume;
        }

        // ------------------------------------------------------------------ Gráficos
        public static bool Fullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        /// <summary>Resoluções disponíveis (sem repetições por frequência), da menor para a maior.</summary>
        public static List<Vector2Int> Resolutions
        {
            get
            {
                var list = new List<Vector2Int>();
                foreach (var r in Screen.resolutions)
                {
                    var v = new Vector2Int(r.width, r.height);
                    if (v.x >= 800 && v.y >= 600 && !list.Contains(v)) list.Add(v);
                }
                var cur = new Vector2Int(Screen.width, Screen.height);
                if (!list.Contains(cur)) list.Add(cur);
                list.Sort((a, b) => a.x * a.y != b.x * b.y ? (a.x * a.y).CompareTo(b.x * b.y) : a.x.CompareTo(b.x));
                return list;
            }
        }

        public static int CurrentResolutionIndex
        {
            get
            {
                var list = Resolutions;
                int i = list.IndexOf(new Vector2Int(Screen.width, Screen.height));
                return i >= 0 ? i : list.Count - 1;
            }
        }

        public static void SetResolution(Vector2Int res, bool fullscreen)
        {
            var mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Screen.SetResolution(res.x, res.y, mode);
            PlayerPrefs.SetInt(P + "resW", res.x);
            PlayerPrefs.SetInt(P + "resH", res.y);
            PlayerPrefs.SetInt(P + "full", fullscreen ? 1 : 0);
        }

        public static string QualityName(int i)
        {
            string n = QualitySettings.names[i];
            switch (n)
            {
                case "Mobile": return "DESEMPENHO";
                case "PC": return "ALTA";
                default: return n.ToUpperInvariant();
            }
        }

        public static void SetQuality(int i)
        {
            i = Mathf.Clamp(i, 0, QualitySettings.names.Length - 1);
            QualitySettings.SetQualityLevel(i, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0; // o nível de qualidade pode trazer outro valor
            PlayerPrefs.SetInt(P + "quality", i);
        }

        public static void SetVSync(bool on)
        {
            VSync = on;
            QualitySettings.vSyncCount = on ? 1 : 0;
            PlayerPrefs.SetInt(P + "vsync", on ? 1 : 0);
        }

        public static void SetFsmPanel(bool on)
        {
            ShowFsmPanel = on;
            PlayerPrefs.SetInt(P + "fsm", on ? 1 : 0);
        }

        public static void ResetDefaults()
        {
            SetMaster(0.9f);
            SetMusic(0.55f);
            SetSfx(0.85f);
            SetVSync(true);
            SetFsmPanel(true);
            PlayerPrefs.Save();
        }

        public static void Save() => PlayerPrefs.Save();
    }
}
