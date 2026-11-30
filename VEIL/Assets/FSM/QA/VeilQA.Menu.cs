#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AulaFSM.Enemy;
using AulaFSM.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace AulaFSM.QA
{
    /// <summary>
    /// Validação dos menus: navega por TODOS os ecrãs com cliques e teclas reais (eventos do Input System),
    /// confirma que cada botão faz o que deve, que as definições são aplicadas, que não há erros nas
    /// transições, e tira capturas de ecrã em vários formatos de ecrã.
    /// O progresso e as definições do jogador são guardados antes e repostos no fim.
    /// </summary>
    public partial class VeilQA
    {
        private int _errors;
        private readonly List<string> _errorLines = new List<string>();
        private int _shot;

        private void OnEnable() => Application.logMessageReceived += OnLog;
        private void OnDisable() => Application.logMessageReceived -= OnLog;

        private void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            _errors++;
            if (_errorLines.Count < 10) _errorLines.Add($"{type}: {msg}");
        }

        // ------------------------------------------------------------------ Entrada simulada
        private static Vector2 ToInput(Rect screenRect) => new Vector2(screenRect.center.x, Screen.height - screenRect.center.y);

        private IEnumerator MoveMouse(Vector2 p)
        {
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = p });
            yield return null;
            yield return null;
        }

        private IEnumerator ClickAt(Vector2 p)
        {
            yield return MoveMouse(p + new Vector2(3f, 0f));
            yield return MoveMouse(p);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = p }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = p });
            yield return null;
            yield return null;
            yield return null;
        }

        private IEnumerator Click(string id, string what = null)
        {
            if (!Widgets.LastRects.TryGetValue(id, out var r))
            {
                Check(false, $"Controlo '{what ?? id}' não está no ecrã");
                yield break;
            }
            yield return ClickAt(ToInput(r));
        }

        private IEnumerator PressKey(UnityEngine.InputSystem.Key key)
        {
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return null;
            yield return null;
        }

        private static IEnumerator Wait(float seconds)
        {
            float t = 0f;
            while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        }

        private IEnumerator Shot(string name)
        {
            yield return null;
            string file = Path.Combine(_outDir, $"{++_shot:00}_{name}_{Screen.width}x{Screen.height}.png");
            if (Application.isBatchMode) RenderCameraTo(file);   // sem janela: renderiza a câmara para uma textura
            else ScreenCapture.CaptureScreenshot(file);
            yield return null;
            yield return null;
            Log($"    captura: {Path.GetFileName(file)}");
        }

        /// <summary>Captura da cena (sem a interface IMGUI) para quando o jogo corre sem janela (-batchmode).</summary>
        private static void RenderCameraTo(string file)
        {
            var cam = Camera.main;
            if (cam == null) return;
            int w = Mathf.Max(640, Screen.width), h = Mathf.Max(360, Screen.height);
            if (w < 1280) { w = 1600; h = 900; }
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(file, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }

        private static bool Visible(string id) => Widgets.LastRects.ContainsKey(id);
        private static object State => GameManager.Instance != null ? GameManager.Instance.StateMachine.CurrentState : null;

        private IEnumerator WaitState<T>(float timeout = 6f)
        {
            float t = 0f;
            while (!(State is T) && t < timeout)
            {
                // o briefing salta-se como um jogador faria (clique/Enter)
                if (typeof(T) == typeof(GamePlayingState) && State is GameReadyState && t > 0.5f) GameManager.Instance.SkipBriefing();
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // ------------------------------------------------------------------ Progresso / definições do jogador
        private readonly Dictionary<string, object> _savedPrefs = new Dictionary<string, object>();

        private static IEnumerable<string> PrefKeys()
        {
            yield return "fsm_unlocked";
            yield return "fsm_gems";
            for (int i = 0; i < 5; i++)
            {
                yield return "fsm_done_" + i; yield return "fsm_stars_" + i;
                yield return "fsm_rank_" + i; yield return "fsm_time_" + i;
            }
            foreach (var k in new[] { "master", "music", "sfx", "vsync", "fsm", "quality", "resW", "resH", "full" }) yield return "veil_set_" + k;
        }

        private void SavePrefs()
        {
            foreach (var k in PrefKeys())
            {
                if (!PlayerPrefs.HasKey(k)) _savedPrefs[k] = null;
                else if (k.StartsWith("fsm_rank_")) _savedPrefs[k] = PlayerPrefs.GetString(k);
                else if (k.StartsWith("fsm_time_") || k == "veil_set_master" || k == "veil_set_music" || k == "veil_set_sfx") _savedPrefs[k] = PlayerPrefs.GetFloat(k);
                else _savedPrefs[k] = PlayerPrefs.GetInt(k);
            }
        }

        private void RestorePrefs()
        {
            foreach (var kv in _savedPrefs)
            {
                if (kv.Value == null) PlayerPrefs.DeleteKey(kv.Key);
                else if (kv.Value is string s) PlayerPrefs.SetString(kv.Key, s);
                else if (kv.Value is int i) PlayerPrefs.SetInt(kv.Key, i);
                else if (kv.Value is float f) PlayerPrefs.SetFloat(kv.Key, f);
            }
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------------ Percurso pelos menus
        private IEnumerator MenuAudit()
        {
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _errors = 0;
            Log("\n=== Menus e interface ===");
            Log($"  tipos de letra: {Ui.FontReport}");

            // Progresso de demonstração (reposto no fim): 4 níveis desbloqueados, 2 concluídos
            PlayerPrefs.SetInt("fsm_unlocked", 4);
            PlayerPrefs.SetInt("fsm_done_0", 1); PlayerPrefs.SetInt("fsm_stars_0", 3); PlayerPrefs.SetString("fsm_rank_0", "S"); PlayerPrefs.SetFloat("fsm_time_0", 74.3f);
            PlayerPrefs.SetInt("fsm_done_1", 1); PlayerPrefs.SetInt("fsm_stars_1", 2); PlayerPrefs.SetString("fsm_rank_1", "B"); PlayerPrefs.SetFloat("fsm_time_1", 118.9f);
            PlayerPrefs.SetInt("fsm_gems", 5);

            LevelManager.CurrentLevel = 1;
            LevelManager.SkipMenu = false;
            GameManager.GoToMenu();
            yield return WaitState<GameMenuState>();
            yield return Wait(1.6f);
            yield return Shot("menu_principal");
            Check(State is GameMenuState && Visible("main/0") && Visible("main/1") && Visible("main/2") && Visible("main/3"),
                "Menu principal: JOGAR, SELEÇÃO DE NÍVEIS, DEFINIÇÕES e SAIR visíveis");

            // Hover (feedback visual) — captura com o rato por cima de um botão
            if (Widgets.LastRects.TryGetValue("main/1", out var hr)) { yield return MoveMouse(ToInput(hr)); yield return Wait(0.4f); yield return Shot("menu_hover"); }

            // --- Seleção de níveis
            yield return Click("main/1", "SELEÇÃO DE NÍVEIS");
            yield return Wait(0.7f);
            Check(Visible("levels/start") && Visible("levels/card0"), "SELEÇÃO DE NÍVEIS abre a página de operações");
            yield return Click("levels/card2", "cartão OP 03");
            yield return Wait(0.5f);
            yield return Shot("selecao_niveis");
            yield return Click("levels/card4", "cartão OP 05 (bloqueado)");
            yield return Wait(0.3f);
            Check(Visible("levels/start"), "Cartão bloqueado não abre nada nem rebenta");
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            Check(Visible("main/0") && !Visible("levels/start"), "Esc na seleção de níveis volta ao menu principal");

            // --- Definições
            yield return Click("main/2", "DEFINIÇÕES");
            yield return Wait(0.7f);
            Check(Visible("settings/tabs/0") && Visible("set/music"), "DEFINIÇÕES abre no separador ÁUDIO");
            if (Widgets.LastRects.TryGetValue("set/music", out var row))
            {
                // pista do slider: 48 % → 88 % da linha
                float x = row.x + row.width * 0.48f + row.width * 0.4f * 0.25f;
                yield return ClickAt(new Vector2(x, Screen.height - row.center.y));
                yield return Wait(0.2f);
                Check(Mathf.Abs(GameSettings.MusicVolume - 0.25f) < 0.04f, $"Slider da música aplica o valor (25 % → {GameSettings.MusicVolume * 100f:0} %) e o volume da música");
                Check(Mathf.Abs(Visuals.Music.Volume - GameSettings.MusicVolume) < 0.001f, "Volume da música aplicado ao AudioSource");
            }
            yield return Shot("definicoes_audio");

            yield return Click("settings/tabs/1", "separador GRÁFICOS");
            yield return Wait(0.5f);
            Check(Visible("set/res") && Visible("set/quality"), "Separador GRÁFICOS com resolução e qualidade");
            yield return Shot("definicoes_graficos");
            int q0 = QualitySettings.GetQualityLevel();
            yield return Click(q0 < QualitySettings.names.Length - 1 ? "set/quality>" : "set/quality<", "qualidade");
            yield return Wait(0.2f);
            int q1 = QualitySettings.GetQualityLevel();
            Check(q1 != q0, $"Qualidade gráfica aplicada ({QualitySettings.names[q0]} → {QualitySettings.names[q1]})");
            yield return Click(q1 > q0 ? "set/quality<" : "set/quality>", "qualidade (repor)");
            bool vs0 = GameSettings.VSync;
            yield return Click("set/vsync", "VSync");
            yield return Wait(0.2f);
            Check(GameSettings.VSync != vs0 && QualitySettings.vSyncCount == (GameSettings.VSync ? 1 : 0), "Sincronização vertical aplicada");
            yield return Click("set/vsync", "VSync (repor)");

            Vector2Int res0 = new Vector2Int(Screen.width, Screen.height);
            yield return Click("set/res<", "resolução anterior");
            yield return Wait(1.2f);
            Vector2Int res1 = new Vector2Int(Screen.width, Screen.height);
            Check(res1 != res0, $"Resolução aplicada ({res0.x}x{res0.y} → {res1.x}x{res1.y})");
            yield return Shot("definicoes_resolucao_menor");
            GameSettings.SetResolution(res0, false);
            yield return Wait(1.2f);

            yield return Click("settings/tabs/2", "separador CONTROLOS");
            yield return Wait(0.5f);
            yield return Shot("definicoes_controlos");
            yield return Click("settings/back", "VOLTAR");
            yield return Wait(0.6f);
            Check(Visible("main/0"), "VOLTAR das definições regressa ao menu principal");

            // --- Jogar → briefing → jogo
            yield return Click("main/0", "JOGAR");
            yield return Wait(0.6f);
            Check(State is GameReadyState, "JOGAR inicia o nível (briefing)");
            yield return Shot("briefing");
            yield return WaitState<GamePlayingState>();
            yield return Wait(0.8f);
            yield return Shot("hud_em_jogo");
            var gm = GameManager.Instance;
            gm.Player.Health.SetInvulnerable(1e6f);

            // --- Pausa
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.8f);
            Check(State is GamePausedState && Visible("pause/0"), "Esc abre o menu de pausa");
            yield return Shot("pausa");
            yield return Click("pause/2", "DEFINIÇÕES (pausa)");
            yield return Wait(0.7f);
            Check(State is GamePausedState && Visible("set/master"), "Definições abrem por cima da pausa");
            yield return Shot("pausa_definicoes");
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            Check(State is GamePausedState && Visible("pause/0"), "Esc nas definições volta à pausa (não retoma o jogo)");
            yield return Click("pause/0", "CONTINUAR");
            yield return Wait(0.3f);
            Check(State is GamePlayingState, "CONTINUAR retoma o jogo");
            Check(Mathf.Approximately(Time.timeScale, 1f), "O tempo volta a correr depois da pausa");

            yield return PressKey(UnityEngine.InputSystem.Key.P);
            yield return Wait(0.6f);
            yield return Click("pause/1", "REINICIAR NÍVEL");
            yield return WaitState<GameReadyState>();
            Check(State is GameReadyState, "REINICIAR NÍVEL recarrega o nível");
            yield return WaitState<GamePlayingState>();

            // --- Vitória
            yield return KillAllGuards();
            yield return WaitState<GameVictoryState>();
            yield return Wait(0.9f);
            yield return Shot("vitoria_animacao");
            yield return Wait(2.2f);
            Check(State is GameVictoryState && Visible("victory/retry") && Visible("victory/menu") && (Visible("victory/next") || !LevelManager.HasNext),
                "Ecrã de vitória com PRÓXIMA OPERAÇÃO, REPETIR e MENU");
            yield return Shot("vitoria");
            yield return Click("victory/retry", "REPETIR");
            yield return WaitState<GameReadyState>();
            Check(State is GameReadyState, "REPETIR recomeça o nível");
            yield return WaitState<GamePlayingState>();

            // --- Derrota
            yield return KillPlayer();
            yield return WaitState<GameOverState>();
            yield return Wait(1.6f);
            Check(State is GameOverState && Visible("defeat/retry") && Visible("defeat/menu"), "Ecrã de derrota com TENTAR NOVAMENTE e MENU");
            yield return Shot("derrota");
            yield return Click("defeat/retry", "TENTAR NOVAMENTE");
            yield return WaitState<GameReadyState>();
            Check(State is GameReadyState, "TENTAR NOVAMENTE recomeça o nível");
            yield return WaitState<GamePlayingState>();
            yield return KillPlayer();
            yield return WaitState<GameOverState>();
            yield return Wait(1.6f);
            yield return Click("defeat/menu", "MENU (derrota)");
            yield return WaitState<GameMenuState>();
            Check(State is GameMenuState, "MENU na derrota volta ao menu principal");

            // --- Próximo nível
            yield return Wait(0.8f);
            yield return Click("main/0", "JOGAR");
            yield return WaitState<GamePlayingState>();
            int before = GameManager.Instance.LevelIndex;
            yield return KillAllGuards();
            yield return WaitState<GameVictoryState>();
            yield return Wait(3.2f);
            yield return Click("victory/next", "PRÓXIMA OPERAÇÃO");
            yield return WaitState<GameReadyState>();
            Check(GameManager.Instance.LevelIndex == before + 1, $"PRÓXIMA OPERAÇÃO carrega o nível {before + 2}");
            yield return WaitState<GamePlayingState>();

            // --- Outros formatos de ecrã
            foreach (var size in new[] { new Vector2Int(1280, 1024), new Vector2Int(1720, 720), new Vector2Int(1366, 768) })
            {
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                yield return Wait(1.2f);
                yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                yield return Wait(0.8f);
                yield return Shot("pausa");
                yield return Click("pause/3", "MENU PRINCIPAL");
                yield return WaitState<GameMenuState>();
                yield return Wait(1.4f);
                yield return Shot("menu_principal");
                yield return Click("main/1");
                yield return Wait(0.8f);
                yield return Shot("selecao_niveis");
                yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                yield return Wait(0.5f);
                yield return Click("main/2");
                yield return Wait(0.7f);
                yield return Click("settings/tabs/1");
                yield return Wait(0.4f);
                yield return Shot("definicoes");
                yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                yield return Wait(0.5f);
                yield return Click("main/0");
                yield return WaitState<GamePlayingState>();
                yield return Wait(0.6f);
                yield return Shot("hud");
                yield return KillAllGuards();
                yield return WaitState<GameVictoryState>();
                yield return Wait(3.2f);
                yield return Shot("vitoria");
                yield return Click("victory/retry");
                yield return WaitState<GamePlayingState>();
                yield return KillPlayer();
                yield return WaitState<GameOverState>();
                yield return Wait(1.6f);
                yield return Shot("derrota");
                yield return Click("defeat/retry");
                yield return WaitState<GamePlayingState>();
                Check(_errors == 0, $"Formato {size.x}x{size.y}: todos os ecrãs desenhados sem erros");
            }
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            yield return Wait(1f);

            Check(_errors == 0, $"Sem erros/exceções durante a navegação ({_errors})");
            foreach (var e in _errorLines) Log("    " + e);

            // --- SAIR (último): confirma que pede ao jogo para fechar
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return Wait(0.6f);
            yield return Click("pause/3");
            yield return WaitState<GameMenuState>();
            yield return Wait(1f);
            RestorePrefs();
            bool awaitingQuit = true;
            Application.wantsToQuit += () =>
            {
                if (!awaitingQuit) return true;
                Log("  [OK] SAIR pede ao jogo para fechar (Application.Quit)");
                Log($"\n=== RESULTADO: {(_failures == 0 ? "OK" : _failures + " FALHAS")} ===");
                File.WriteAllText(Path.Combine(_outDir, "qa_report.txt"), _report.ToString());
                return true;
            };
            yield return Click("main/3", "SAIR");
            yield return Wait(3f);
            awaitingQuit = false;
            Check(false, "SAIR não fechou o jogo");
        }

        /// <summary>Termina a missão do nível: elimina os guardas e cumpre os objetivos obrigatórios.</summary>
        private IEnumerator KillAllGuards()
        {
            foreach (var e in new List<EnemyAI>(EnemyAI.All))
                if (e != null && !e.Health.IsDead) e.ReceiveHit(9999f, e.transform.position - e.transform.forward);
            yield return null;
            var m = Mission.MissionManager.Instance;
            if (m == null) yield break;
            for (int pass = 0; pass < 3; pass++)
                foreach (var o in new List<Mission.ObjectiveState>(m.Objectives))
                    if (!o.Optional && !o.Done) m.Report(o.Def.type, o.Def.tag, 999);
            yield return null;
        }

        private IEnumerator KillPlayer()
        {
            var p = GameManager.Instance.Player;
            typeof(Health).GetField("_invulnerableUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(p.Health, 0f);
            p.Health.TakeDamage(9999f, p.transform.position + Vector3.forward);
            yield return null;
        }
    }
}
#endif
