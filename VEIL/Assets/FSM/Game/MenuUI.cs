using System.Collections;
using System.Collections.Generic;
using AulaFSM.Core;
using AulaFSM.Enemy;
using AulaFSM.UI;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Todos os ecrãs do jogo, com uma identidade visual única (ver UI/VeilUI.cs):
    ///   Menu principal · Seleção de níveis · Definições · Briefing (Preparar) · Pausa · Vitória · Derrota.
    /// O ecrã visível depende do ESTADO da FSM do jogo (Menu, Preparar, Pausa, Vitória, Game Over);
    /// dentro do Menu e da Pausa há "páginas" (principal, níveis, definições) com transições animadas.
    /// Tudo é desenhado em coordenadas virtuais de 1080 de altura (adapta-se a qualquer formato de ecrã).
    /// </summary>
    public class MenuUI : MonoBehaviour
    {
        public const string GameTitle = "VEIL";
        public const string GameSubtitle = "LÂMINA SILENCIOSA";

        private enum Page { Root, Levels, Settings }

        private static MenuUI _instance;

        private Page _page = Page.Root;
        private Page _nextPage;
        private float _pageStart, _exitStart = -1f;
        private IState _state;
        private float _stateStart;
        private int _selectedLevel = -1;
        private int _settingsTab;
        private float _resetConfirmUntil = -1f;

        // Fundo desfocado (pausa, vitória, derrota)
        private Texture2D _backdrop;
        private bool _capturePending;

        // Vitória: sons já tocados nesta animação
        private int _victoryStarsPlayed;
        private bool _victoryStampPlayed;

        /// <summary>O menu de pausa tem uma página aberta: Esc volta atrás em vez de retomar o jogo.</summary>
        public static bool CapturesEscape =>
            _instance != null && _instance._state is GamePausedState && (_instance._page != Page.Root || _instance._exitStart >= 0f);

        private void Awake()
        {
            _instance = this;
            Music.EnsurePlaying();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_backdrop != null) Destroy(_backdrop);
        }

        // =====================================================================  Ciclo de desenho
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return; // a lógica corre uma vez por frame
            var gm = GameManager.Instance;
            if (gm == null || gm.StateMachine.CurrentState == null) return;
            GUI.depth = -10; // por cima do HUD

            Ui.BeginFrame();
            if (gm.StateMachine.CurrentState != _state) OnStateChanged(gm.StateMachine.CurrentState);
            if (_capturePending) return; // este frame é capturado para o fundo desfocado

            // Transição de saída de página → troca → entrada
            if (_exitStart >= 0f && Ui.T - _exitStart > 0.14f)
            {
                _page = _nextPage;
                _pageStart = Ui.T;
                _exitStart = -1f;
                Nav.Reset();
            }
            float pageAlpha = _exitStart >= 0f ? 1f - Ui.EaseOut((Ui.T - _exitStart) / 0.14f) : 1f;
            float since = Ui.T - _pageStart;

            switch (_state)
            {
                case GameMenuState _: DrawMenuState(gm, since, pageAlpha); break;
                case GameReadyState _: DrawBriefing(gm, Ui.T - _stateStart); break;
                case GamePausedState _: DrawPauseState(gm, since, pageAlpha); break;
                case GameVictoryState _: DrawVictory(gm, Ui.T - _stateStart); break;
                case GameOverState _: DrawDefeat(gm, Ui.T - _stateStart); break;
            }
        }

        private void OnStateChanged(IState state)
        {
            _state = state;
            _stateStart = Ui.T;
            _page = Page.Root;
            _pageStart = Ui.T;
            _exitStart = -1f;
            Nav.Reset();
            _victoryStarsPlayed = 0;
            _victoryStampPlayed = false;
            if (state is GamePausedState || state is GameVictoryState || state is GameOverState)
                StartCoroutine(CaptureBackdrop());
        }

        private void GoTo(Page page)
        {
            if (_exitStart >= 0f) return;
            _nextPage = page;
            _exitStart = Ui.T;
        }

        /// <summary>Entrada da página: desliza 28 px e aparece (com o fator da saída).</summary>
        private static void PageMotion(float since, float exitAlpha)
        {
            float k = Ui.EaseOut(since / 0.35f);
            Ui.Alpha = k * exitAlpha;
            Ui.Offset = new Vector2((1f - k) * 28f - (1f - exitAlpha) * 18f, 0f);
        }

        private static void ResetMotion()
        {
            Ui.Alpha = 1f;
            Ui.Offset = Vector2.zero;
        }

        private static float Lx => Mathf.Max(80f, Ui.W * 0.065f);

        // =====================================================================  Fundo desfocado
        private IEnumerator CaptureBackdrop()
        {
            _capturePending = true;
            yield return new WaitForEndOfFrame();
            Texture2D shot = null;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
                int w = Mathf.Max(16, shot.width / 8), h = Mathf.Max(16, shot.height / 8);
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                var half = RenderTexture.GetTemporary(shot.width / 2, shot.height / 2, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(shot, half);
                Graphics.Blit(half, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                if (_backdrop == null || _backdrop.width != w || _backdrop.height != h)
                {
                    if (_backdrop != null) Destroy(_backdrop);
                    _backdrop = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                }
                _backdrop.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                RenderTexture.ReleaseTemporary(half);
                Blur(_backdrop, 3);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[MenuUI] Não foi possível capturar o fundo: " + e.Message);
            }
            finally
            {
                if (shot != null) Destroy(shot);
                _capturePending = false;
            }
        }

        /// <summary>Desfocagem separável (caixa repetida ≈ gaussiana) numa textura pequena.</summary>
        private static void Blur(Texture2D tex, int passes)
        {
            int w = tex.width, h = tex.height;
            var a = tex.GetPixels();
            var b = new Color[a.Length];
            const int r = 3;
            for (int p = 0; p < passes; p++)
            {
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color s = Color.clear;
                    for (int k = -r; k <= r; k++) s += a[y * w + Mathf.Clamp(x + k, 0, w - 1)];
                    b[y * w + x] = s / (2 * r + 1);
                }
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color s = Color.clear;
                    for (int k = -r; k <= r; k++) s += b[Mathf.Clamp(y + k, 0, h - 1) * w + x];
                    a[y * w + x] = s / (2 * r + 1);
                }
            }
            for (int i = 0; i < a.Length; i++) a[i].a = 1f;
            tex.SetPixels(a);
            tex.Apply();
        }

        private void DrawBackdrop(Color tint)
        {
            var full = new Rect(0, 0, Ui.W, Ui.H);
            if (_backdrop != null) Ui.Tex(full, _backdrop, Color.white);
            Ui.Fill(full, tint);
        }

        // =====================================================================  MENU (principal / níveis / definições)
        private void DrawMenuState(GameManager gm, float since, float exitAlpha)
        {
            if (_selectedLevel < 0) _selectedLevel = LevelManager.CurrentLevel;
            DrawSurveillanceBackground(gm, _page == Page.Root ? 0f : 1f);

            PageMotion(since, exitAlpha);
            switch (_page)
            {
                case Page.Root: DrawMainMenu(gm, since); break;
                case Page.Levels: DrawLevelSelect(gm, since); break;
                case Page.Settings: DrawSettings(since, false); break;
            }
            ResetMotion();
            DrawTopBar(gm);
            Ui.Atmosphere(0.045f, 1f, 0.75f);
        }

        /// <summary>
        /// O nível real (com os guardas a patrulhar) visto como uma "câmara de vigilância":
        /// escurecido à esquerda, moldura com REC, coordenadas e linha de varrimento.
        /// </summary>
        private void DrawSurveillanceBackground(GameManager gm, float dim)
        {
            var full = new Rect(0, 0, Ui.W, Ui.H);
            float d = Ui.Smooth("menu#dim", dim, 6f);
            Ui.Fill(full, Ui.A(Ui.Black, 0.28f + 0.5f * d));
            Ui.Tex(new Rect(0, 0, Ui.W * 0.66f, Ui.H), Ui.HGradient, Ui.A(Ui.Black, 0.94f * (1f - d)));
            Ui.Fill(new Rect(0, 0, Lx * 0.5f, Ui.H), Ui.A(Ui.Black, 0.4f * (1f - d)));

            float a = 1f - d;
            if (a < 0.02f) return;
            Ui.Alpha = a;
            var fr = new Rect(Ui.W * 0.54f, 130f, Ui.W * 0.42f, Ui.H - 300f);
            Ui.GridArea(fr, 0.04f);
            Ui.Brackets(fr, Ui.A(Ui.TextDim, 0.55f), 26f, 2f);
            int level = gm.LevelIndex;
            Ui.Text(new Rect(fr.x + 22f, fr.y + 16f, 400f, 20f), $"CAM-0{level + 1}  //  SETOR {gm.Level.Name.ToUpperInvariant()}", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);
            bool blink = Mathf.Repeat(Ui.T, 1.2f) < 0.75f;
            if (blink) Ui.Fill(new Rect(fr.xMax - 92f, fr.y + 21f, 10f, 10f), Ui.Accent);
            Ui.Text(new Rect(fr.xMax - 76f, fr.y + 16f, 60f, 20f), "REC", 14f, Ui.TextMain, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);

            // Linha de varrimento
            float sy = fr.y + Mathf.Repeat(Ui.T * 60f, fr.height);
            Ui.HLine(fr.x + 2f, sy, fr.width - 4f, Ui.A(Ui.Accent, 0.22f));
            Ui.Fill(new Rect(fr.x + 2f, sy - 24f, fr.width - 4f, 24f), Ui.A(Ui.Accent, 0.025f));

            // Mira central
            Vector2 c = fr.center;
            Ui.HLine(c.x - 22f, c.y, 14f, Ui.A(Ui.TextDim, 0.6f)); Ui.HLine(c.x + 8f, c.y, 14f, Ui.A(Ui.TextDim, 0.6f));
            Ui.VLine(c.x, c.y - 22f, 14f, Ui.A(Ui.TextDim, 0.6f)); Ui.VLine(c.x, c.y + 8f, 14f, Ui.A(Ui.TextDim, 0.6f));

            var cam = Camera.main;
            Vector3 p = cam != null ? cam.transform.position : Vector3.zero;
            Ui.Text(new Rect(fr.x + 22f, fr.yMax - 36f, 600f, 20f), $"X {p.x,7:000.0}   Z {p.z,7:000.0}   ALT {p.y:00.0}", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 1f);
            int alive = 0;
            foreach (var e in EnemyAI.All) if (e != null && !e.Health.IsDead) alive++;
            Ui.Text(new Rect(fr.xMax - 322f, fr.yMax - 36f, 300f, 20f), $"ALVOS DETETADOS  {alive:00}", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleRight, 1f);
            Ui.Alpha = 1f;
        }

        private static void DrawTopBar(GameManager gm)
        {
            Ui.HLine(Lx, 64f, Ui.W - 2f * Lx, Ui.A(Ui.Line, 0.8f));
            Ui.Text(new Rect(Lx, 34f, 600f, 22f), $"{GameTitle} // TERMINAL DE OPERAÇÕES", 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            var now = System.DateTime.Now;
            Ui.Text(new Rect(Ui.W - Lx - 400f, 34f, 400f, 22f), $"{now:dd.MM.yyyy}   {now:HH:mm:ss}", 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleRight, 2f);
        }

        // ------------------------------------------------------------------ Menu principal
        private void DrawMainMenu(GameManager gm, float since)
        {
            float x = Lx;
            float logoK = Ui.EaseOut(since / 0.7f);
            Ui.Text(new Rect(x, 168f, 600f, 24f), "// " + GameSubtitle, 16f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleLeft, 3f);
            var old = Ui.Alpha;
            Ui.Alpha = old * logoK;
            Ui.Text(new Rect(x - 6f, 190f, 900f, 200f), GameTitle, 200f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 26f + 14f * (1f - logoK));
            Ui.Alpha = old;
            Ui.Fill(new Rect(x, 396f, 110f * logoK, 4f), Ui.Accent);
            Ui.Text(new Rect(x, 418f, 700f, 34f), "Infiltração tática. Elimina os alvos sem seres visto.", 24f, Ui.TextDim, Ui.Font.Light);

            int done = 0, stars = 0;
            for (int i = 0; i < LevelManager.Count; i++) { if (LevelManager.IsCompleted(i)) done++; stars += LevelManager.BestStars(i); }
            int cur = LevelManager.CurrentLevel;

            float bw = Mathf.Min(560f, Ui.W * 0.36f), bh = 76f, gap = 14f, y = 500f;
            string[] labels = { "JOGAR", "SELEÇÃO DE NÍVEIS", "DEFINIÇÕES", "SAIR" };
            string[] subs =
            {
                $"OPERAÇÃO {cur + 1:00} — {LevelData.All[cur].Name.ToUpperInvariant()}",
                $"{done}/{LevelManager.Count} OPERAÇÕES CONCLUÍDAS",
                "ÁUDIO · GRÁFICOS · CONTROLOS",
                "TERMINAR SESSÃO"
            };
            for (int i = 0; i < labels.Length; i++)
            {
                float k = Ui.Enter(since, i + 2);
                var r = new Rect(x + (1f - k) * 40f, y + i * (bh + gap), bw, bh);
                var oldA = Ui.Alpha;
                Ui.Alpha = oldA * k;
                bool clicked = Widgets.Button("main/" + i, r, labels[i], subs[i], i == 0 ? Widgets.Kind.Primary : Widgets.Kind.Normal, true, $"0{i + 1}");
                Ui.Alpha = oldA;
                if (!clicked) continue;
                switch (i)
                {
                    case 0: gm.RequestStart(); break;
                    case 1: _selectedLevel = LevelManager.CurrentLevel; GoTo(Page.Levels); break;
                    case 2: _settingsTab = 0; GoTo(Page.Settings); break;
                    case 3: Quit(); break;
                }
            }

            // Progresso da campanha
            float py = Ui.H - 128f;
            Widgets.SectionLabel(x, py, bw, "PROGRESSO DA CAMPANHA");
            Widgets.Segments(new Rect(x, py + 34f, 220f, 8f), done / (float)LevelManager.Count, LevelManager.Count, Ui.Accent, Ui.Line, 4f);
            Ui.Text(new Rect(x + 236f, py + 26f, 60f, 24f), $"{done}/{LevelManager.Count}", 16f, Ui.TextDim, Ui.Font.Mono);
            Ui.IconAt(new Rect(x + 310f, py + 29f, 16f, 16f), Ui.Icon.Diamond, Ui.Gem);
            Ui.Text(new Rect(x + 334f, py + 26f, 80f, 24f), LevelManager.TotalGems.ToString(), 16f, Ui.TextDim, Ui.Font.Mono);
            Ui.IconAt(new Rect(x + 400f, py + 28f, 18f, 18f), Ui.Icon.Star, Ui.Accent);
            Ui.Text(new Rect(x + 426f, py + 26f, 120f, 24f), $"{stars}/{LevelManager.Count * 3}", 16f, Ui.TextDim, Ui.Font.Mono);

            DrawNavHints("↑↓ NAVEGAR", "ENTER SELECIONAR");
        }

        private static void DrawNavHints(params string[] hints)
        {
            float x = Ui.W - Lx;
            float y = Ui.H - 72f;
            for (int i = hints.Length - 1; i >= 0; i--)
            {
                string h = hints[i];
                int sp = h.IndexOf(' ');
                string key = h.Substring(0, sp), label = h.Substring(sp + 1);
                float lw = Ui.TextWidth(label, 14f, Ui.Font.Mono, 1.5f);
                x -= lw;
                Ui.Text(new Rect(x, y, lw + 4f, 28f), label, 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);
                float kw = Mathf.Max(34f, Ui.TextWidth(key, 14f, Ui.Font.Mono) + 18f);
                x -= kw + 10f;
                Widgets.KeyCap(new Rect(x, y + 1f, kw, 26f), key, 14f);
                x -= 34f;
            }
        }

        private static void Quit()
        {
            GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
            Application.Quit();
        }

        // ------------------------------------------------------------------ Seleção de níveis
        private void DrawLevelSelect(GameManager gm, float since)
        {
            float x = Lx;
            if (Widgets.BackButton("levels/back", new Rect(x, 92f, 200f, 40f))) GoTo(Page.Root);
            Ui.Text(new Rect(x, 150f, 1000f, 64f), "SELEÇÃO DE OPERAÇÃO", 54f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 5f);
            int unlocked = 0;
            for (int i = 0; i < LevelManager.Count; i++) if (LevelManager.IsUnlocked(i)) unlocked++;
            Ui.Text(new Rect(x, 214f, 800f, 22f), $"{unlocked}/{LevelManager.Count} OPERAÇÕES DESBLOQUEADAS  ·  CLICA NUM CARTÃO PARA VER OS DETALHES", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);

            // Teclado: ←/→ muda o nível selecionado
            if (Nav.X != 0)
            {
                int s = _selectedLevel;
                do s += Nav.X; while (s >= 0 && s < LevelManager.Count && !LevelManager.IsUnlocked(s));
                if (s >= 0 && s < LevelManager.Count) { _selectedLevel = s; Ui.SoundTick(); }
            }

            // Cartões em filas de 5 (a campanha tem 10 operações em 5 fases de dificuldade)
            int n = LevelManager.Count;
            int perRow = Mathf.Min(5, n);
            int rowsN = Mathf.CeilToInt(n / (float)perRow);
            float aw = Mathf.Min(Ui.W - 2f * x, 1720f);
            float x0 = (Ui.W - aw) / 2f;
            const float gap = 18f;
            float cw = (aw - gap * (perRow - 1)) / perRow;
            float panelH = 200f;
            float cy = 250f;
            float ch = Mathf.Min(rowsN == 1 ? 420f : 262f, (Ui.H - 92f - panelH - cy - gap * rowsN - 8f) / rowsN);
            for (int i = 0; i < n; i++)
            {
                float k = Ui.Enter(since, i + 1, 0.035f);
                int col = i % perRow, row = i / perRow;
                var r = new Rect(x0 + col * (cw + gap), cy + row * (ch + gap) + (1f - k) * 30f, cw, ch);
                var oldA = Ui.Alpha;
                Ui.Alpha = oldA * k;
                if (DrawLevelCard(r, i)) _selectedLevel = i;
                Ui.Alpha = oldA;
            }

            // Detalhes do nível selecionado + iniciar
            var lvl = LevelData.All[_selectedLevel];
            var mdef = lvl.Mission;
            var panel = new Rect(x0, cy + rowsN * (ch + gap) + 8f, aw, panelH);
            Ui.PanelBox(panel, 0.9f);
            float px = panel.x + 34f, pyy = panel.y + 22f;
            string code = mdef != null && !string.IsNullOrEmpty(mdef.codename) ? $"  ·  {mdef.codename}" : "";
            Ui.Text(new Rect(px, pyy, 900f, 20f), $"OPERAÇÃO {_selectedLevel + 1:00}{code}  ·  {LevelData.TierName(_selectedLevel)}", 14f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(px, pyy + 22f, 700f, 52f), lvl.Name.ToUpperInvariant(), 42f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 4f);
            // Colunas proporcionais: descrição | recordes | iniciar
            float leftW = aw * 0.4f;
            float startW = Mathf.Clamp(aw * 0.24f, 280f, 420f);
            float midX = panel.x + 34f + leftW + 30f;
            float midW = panel.xMax - 34f - startW - 30f - midX;
            Ui.Text(new Rect(px, pyy + 78f, leftW, 26f), lvl.Location, 20f, Ui.TextDim, Ui.Font.Light);
            int req = 0, opt = 0;
            if (mdef != null) foreach (var o in mdef.objectives) { if (o.optional) opt++; else req++; }
            Ui.Text(new Rect(px, pyy + 112f, leftW, 22f), $"{req} OBJETIVOS  ·  {opt} OPCIONAIS  ·  {lvl.GuardCount} GUARDAS  ·  {lvl.CameraCount} CÂMARAS", 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1f);
            Ui.Text(new Rect(px, pyy + 136f, leftW, 22f), Composition(lvl), 13f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1f);

            // Recordes
            string rank = LevelManager.BestRank(_selectedLevel);
            float best = LevelManager.BestTime(_selectedLevel);
            Ui.VLine(midX - 16f, pyy, 150f, Ui.A(Ui.Line, 0.8f));
            StatBlock(new Rect(midX, pyy + 6f, 120f, 110f), "MELHOR NOTA", string.IsNullOrEmpty(rank) ? "—" : rank, rank == "S" ? Ui.Accent : Ui.TextMain);
            StatBlock(new Rect(midX + 140f, pyy + 6f, 190f, 110f), "MELHOR TEMPO", best > 0f ? FormatTime(best) : "—:—", Ui.TextMain);
            if (midW >= 480f)
            {
                Ui.Text(new Rect(midX + 350f, pyy + 6f, 160f, 20f), "ESTRELAS", 13f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
                Widgets.Stars(new Rect(midX + 350f, pyy + 40f, 120f, 30f), LevelManager.BestStars(_selectedLevel));
            }
            else Widgets.Stars(new Rect(midX, pyy + 112f, 96f, 24f), LevelManager.BestStars(_selectedLevel));

            bool canStart = LevelManager.IsUnlocked(_selectedLevel);
            if (canStart && Nav.ConsumeUnfocusedActivate()) _startRequested = true; // Enter sem foco = iniciar
            var start = new Rect(panel.xMax - 34f - startW, panel.center.y - 42f, startW, 84f);
            if (Widgets.Button("levels/start", start, "INICIAR OPERAÇÃO", canStart ? $"OP {_selectedLevel + 1:00} · {lvl.GuardCount} ALVOS" : "BLOQUEADA", Widgets.Kind.Primary, canStart))
            {
                if (_selectedLevel == LevelManager.CurrentLevel) gm.RequestStart();
                else GameManager.LoadLevel(_selectedLevel);
            }

            // Repor progresso (pede confirmação)
            bool confirming = Ui.T < _resetConfirmUntil;
            var reset = new Rect(x0, Ui.H - 74f, 380f, 40f);
            if (Widgets.Button("levels/reset", reset, confirming ? "CONFIRMAR: APAGAR PROGRESSO?" : "REPOR PROGRESSO", null, Widgets.Kind.Ghost, true, null, 16f))
            {
                if (confirming)
                {
                    LevelManager.ResetProgress();
                    _selectedLevel = 0;
                    _resetConfirmUntil = -1f;
                }
                else _resetConfirmUntil = Ui.T + 3f;
            }
            DrawNavHints("←→ OPERAÇÃO", "ENTER INICIAR", "ESC VOLTAR");
        }

        private static string Composition(LevelData lvl)
        {
            var counts = new Dictionary<GuardType, int>();
            foreach (var row in lvl.Map)
                foreach (char c in row)
                    if (LevelData.TryGetGuardType(c, out var t)) { counts.TryGetValue(t, out int k); counts[t] = k + 1; }
            var parts = new List<string>();
            foreach (var kv in counts) parts.Add($"{kv.Value}× {GuardTypeSettings.ProfileFor(kv.Key).displayName.ToUpperInvariant()}");
            return string.Join("  ·  ", parts);
        }

        private static void StatBlock(Rect r, string label, string value, Color c)
        {
            Ui.Text(new Rect(r.x, r.y, r.width, 20f), label, 13f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(r.x, r.y + 22f, r.width, 60f), value, 44f, c, Ui.Font.Display, TextAnchor.MiddleLeft, 2f);
        }

        public static string FormatTime(float seconds)
        {
            int m = Mathf.FloorToInt(seconds / 60f);
            float s = seconds - m * 60f;
            return $"{m:00}:{s:00.0}";
        }

        /// <summary>Cartão de um nível. Devolve true quando é clicado (e está desbloqueado).</summary>
        private bool DrawLevelCard(Rect r, int i)
        {
            bool unlocked = LevelManager.IsUnlocked(i);
            bool done = LevelManager.IsCompleted(i);
            bool selected = i == _selectedLevel;
            string id = "levels/card" + i;
            bool hover = unlocked && Ui.Contains(r, Ui.Mouse);
            float h = Ui.Smooth(id + "#h", hover ? 1f : 0f, 14f);
            float sel = Ui.Smooth(id + "#s", selected ? 1f : 0f, 12f);
            r.y -= 8f * sel;

            Ui.Fill(r, Ui.A(Color.Lerp(Ui.Panel, Ui.PanelHi, Mathf.Max(h, sel) * 0.8f), 0.93f));
            Ui.Frame(r, Color.Lerp(Color.Lerp(Ui.Line, Ui.LineHi, h), Ui.Accent, sel));
            if (sel > 0.01f)
            {
                Ui.Fill(new Rect(r.x, r.y, r.width, 4f), Ui.A(Ui.Accent, sel));
                Ui.Tex(new Rect(r.x - 40f, r.yMax - 40f, r.width + 80f, 120f), Ui.Glow, Ui.A(Ui.Accent, 0.12f * sel));
            }

            float pad = 18f;
            Ui.Text(new Rect(r.x + pad, r.y + 16f, 100f, 20f), $"OP {i + 1:00}", 15f, selected ? Ui.Accent : Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            string status = !unlocked ? "BLOQUEADA" : done ? "CONCLUÍDA" : "DISPONÍVEL";
            Color sc = !unlocked ? Ui.TextFaint : done ? Ui.Ok : Ui.Accent;
            float chipW = Ui.TextWidth(status, 13f, Ui.Font.Mono, 1.5f) + 18f;
            Widgets.Chip(new Rect(r.xMax - pad - chipW, r.y + 14f, chipW, 24f), status, sc);

            // Mini-mapa do nível (gerado a partir do mapa em texto, com a proporção real)
            var lvlData = LevelData.All[i];
            float aspect = lvlData.Cols / (float)Mathf.Max(1, lvlData.RowsCount);
            float mw = r.width - 2f * pad;
            float mh = Mathf.Max(40f, r.height - 140f);
            float mwFit = Mathf.Min(mw, mh * aspect);
            mh = mwFit / aspect;
            var map = new Rect(r.x + pad + (mw - mwFit) / 2f, r.y + 48f, mwFit, mh);
            Ui.Fill(new Rect(map.x - 4f, map.y - 4f, map.width + 8f, map.height + 8f), Ui.Black);
            Ui.Tex(map, LevelPreview(i), unlocked ? Color.white : new Color(0.35f, 0.35f, 0.35f, 1f));
            Ui.Brackets(new Rect(map.x - 4f, map.y - 4f, map.width + 8f, map.height + 8f), Ui.A(Ui.LineHi, 0.9f), 10f, 1.5f);
            if (!unlocked)
            {
                Ui.Fill(map, Ui.A(Ui.Black, 0.55f));
                Ui.IconAt(new Rect(map.center.x - 22f, map.center.y - 26f, 44f, 44f), Ui.Icon.Lock, Ui.TextDim);
                Ui.Text(new Rect(map.x, map.center.y + 24f, map.width, 20f), $"CONCLUI A OP {i:00}", 13f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleCenter, 1.5f);
            }

            float by = map.yMax + 8f;
            var lvl = lvlData;
            Ui.Text(new Rect(r.x + pad, by, r.width - 2 * pad, 32f), unlocked ? lvl.Name.ToUpperInvariant() : "████████", 24f, unlocked ? Ui.TextMain : Ui.TextFaint, Ui.Font.Display, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(r.x + pad, by + 30f, r.width - 2 * pad, 18f), $"{LevelData.TierName(i)}  ·  {lvl.GuardCount} GUARDAS", 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.2f);
            Widgets.Stars(new Rect(r.x + pad, r.yMax - 30f, 72f, 18f), LevelManager.BestStars(i));
            string rank = LevelManager.BestRank(i);
            if (!string.IsNullOrEmpty(rank))
            {
                var rr = new Rect(r.xMax - pad - 30f, r.yMax - 36f, 30f, 26f);
                Ui.Frame(rr, rank == "S" ? Ui.Accent : Ui.LineHi);
                Ui.Text(rr, rank, 20f, rank == "S" ? Ui.Accent : Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleCenter);
            }

            // Clique: seleciona; clicar no já selecionado (ou duplo clique) inicia
            Widgets.Mark(id, r);
            if (!unlocked) return false;
            if (hover && Ui.MouseReleased)
            {
                if (selected && Ui.T - _lastCardClick < 0.4f) _startRequested = true;
                _lastCardClick = Ui.T;
                Ui.SoundTick();
                return true;
            }
            if (_startRequested && selected)
            {
                _startRequested = false;
                var gm = GameManager.Instance;
                if (_selectedLevel == LevelManager.CurrentLevel) gm.RequestStart();
                else GameManager.LoadLevel(_selectedLevel);
                Ui.SoundConfirm();
            }
            return false;
        }

        private float _lastCardClick = -1f;
        private bool _startRequested;

        private static readonly Dictionary<int, Texture2D> Previews = new Dictionary<int, Texture2D>();

        private static Texture2D LevelPreview(int i)
        {
            if (Previews.TryGetValue(i, out var t) && t != null) return t;
            var map = LevelData.All[i].Map;
            int rows = map.Length, cols = 0;
            foreach (var row in map) cols = Mathf.Max(cols, row.Length);
            t = new Texture2D(cols, rows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                char c = x < map[y].Length ? map[y][x] : '.';
                Color col;
                switch (c)
                {
                    case 'W': col = new Color(0.55f, 0.57f, 0.62f); break;
                    case '#': case 'U': case 'N': case 'V': case 'R': case 'A': case 'Q': case 'Y': col = new Color(0.34f, 0.36f, 0.39f); break;
                    case 'B': col = new Color(0.45f, 0.47f, 0.5f); break;
                    case 'o': case 'J': case 'M': case 'L': col = new Color(0.2f, 0.22f, 0.25f); break;
                    case 'G': col = Ui.Gem; break;
                    case 'P': col = Color.white; break;
                    case 'T': case 'I': col = new Color(0.45f, 0.85f, 1f); break;
                    case 'D': case 'K': col = Ui.Warn; break;
                    case 'X': col = new Color(1f, 0.6f, 0.25f); break;
                    case 'C': col = new Color(0.75f, 0.3f, 0.25f); break;
                    case 'Z': col = Ui.Ok; break;
                    default: col = LevelData.TryGetGuardType(c, out _) ? Ui.Accent : new Color(0.075f, 0.082f, 0.095f); break;
                }
                t.SetPixel(x, rows - 1 - y, col);
            }
            t.Apply();
            Previews[i] = t;
            return t;
        }

        // ------------------------------------------------------------------ Definições
        private void DrawSettings(float since, bool inPause)
        {
            float pw = Mathf.Min(1120f, Ui.W - 2f * Lx);
            float px = (Ui.W - pw) / 2f;
            if (Widgets.BackButton("settings/back", new Rect(px, 92f, 200f, 40f))) GoTo(Page.Root);
            Ui.Text(new Rect(px, 150f, 900f, 64f), "DEFINIÇÕES", 54f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 5f);
            Ui.Text(new Rect(px, 214f, 900f, 22f), "AS ALTERAÇÕES SÃO APLICADAS E GUARDADAS DE IMEDIATO", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);

            _settingsTab = Widgets.Tabs("settings/tabs", new Rect(px, 262f, pw, 56f), new[] { "ÁUDIO", "GRÁFICOS", "CONTROLOS" }, _settingsTab);
            var body = new Rect(px, 336f, pw, Ui.H - 336f - 110f);
            Ui.PanelBox(body, 0.9f, false);

            float rowH = 76f, y = body.y + 14f, rx = body.x + 14f, rw = body.width - 28f;
            switch (_settingsTab)
            {
                case 0:
                    float v = Widgets.Slider("set/master", new Rect(rx, y, rw, rowH), "Volume geral", GameSettings.MasterVolume, "TODO O SOM DO JOGO");
                    if (!Mathf.Approximately(v, GameSettings.MasterVolume)) GameSettings.SetMaster(v);
                    v = Widgets.Slider("set/music", new Rect(rx, y + rowH, rw, rowH), "Música", GameSettings.MusicVolume, "AMBIENTE PROCEDIMENTAL");
                    if (!Mathf.Approximately(v, GameSettings.MusicVolume)) GameSettings.SetMusic(v);
                    v = Widgets.Slider("set/sfx", new Rect(rx, y + 2 * rowH, rw, rowH), "Efeitos sonoros", GameSettings.SfxVolume, "GOLPES, DISPAROS, ALERTAS, INTERFACE");
                    if (!Mathf.Approximately(v, GameSettings.SfxVolume)) GameSettings.SetSfx(v);
                    Ui.Text(new Rect(rx + 24f, y + 3 * rowH + 24f, rw, 22f), "Toda a música e efeitos são sintetizados em tempo real pelo jogo.", 18f, Ui.TextFaint, Ui.Font.Light);
                    break;
                case 1:
                    DrawGraphicsSettings(rx, y, rw, rowH);
                    break;
                default:
                    DrawControls(body);
                    break;
            }

            if (_settingsTab < 2 && Widgets.Button("settings/defaults", new Rect(px, Ui.H - 92f, 330f, 40f), "REPOR PREDEFINIÇÕES", null, Widgets.Kind.Ghost, true, null, 16f))
                GameSettings.ResetDefaults();
            DrawNavHints("TAB SEPARADOR", "↑↓ OPÇÃO", "←→ AJUSTAR", "ESC VOLTAR");
        }

        private static void DrawGraphicsSettings(float rx, float y, float rw, float rowH)
        {
            var res = GameSettings.Resolutions;
            int ri = GameSettings.CurrentResolutionIndex;
            bool full = GameSettings.Fullscreen;
            string hint = Application.isEditor ? "APLICA-SE NA VERSÃO COMPILADA" : $"{res.Count} DISPONÍVEIS";
            int d = Widgets.Selector("set/res", new Rect(rx, y, rw, rowH), "Resolução", $"{res[ri].x} × {res[ri].y}", hint, ri > 0, ri < res.Count - 1);
            if (d != 0) GameSettings.SetResolution(res[Mathf.Clamp(ri + d, 0, res.Count - 1)], full);

            d = Widgets.Selector("set/mode", new Rect(rx, y + rowH, rw, rowH), "Modo de ecrã", full ? "ECRÃ INTEIRO" : "JANELA", null);
            if (d != 0) GameSettings.SetResolution(res[ri], !full);

            int q = QualitySettings.GetQualityLevel();
            d = Widgets.Selector("set/quality", new Rect(rx, y + 2 * rowH, rw, rowH), "Qualidade gráfica", GameSettings.QualityName(q), "SOMBRAS, ANTI-ALIASING, TEXTURAS", q > 0, q < QualitySettings.names.Length - 1);
            if (d != 0) GameSettings.SetQuality(q + d);

            bool vs = Widgets.Toggle("set/vsync", new Rect(rx, y + 3 * rowH, rw, rowH), "Sincronização vertical", GameSettings.VSync, "EVITA CORTES NA IMAGEM");
            if (vs != GameSettings.VSync) GameSettings.SetVSync(vs);

            bool fsm = Widgets.Toggle("set/fsm", new Rect(rx, y + 4 * rowH, rw, rowH), "Painel das máquinas de estados", GameSettings.ShowFsmPanel, "TECLA F1 DURANTE O JOGO");
            if (fsm != GameSettings.ShowFsmPanel) GameSettings.SetFsmPanel(fsm);
        }

        private static readonly string[,] Controls =
        {
            { "CLIQUE", "Mover para o ponto clicado" },
            { "ARRASTAR", "Manter o botão: o destino segue o rato" },
            { "CLIQUE NUM GUARDA", "Perseguir o guarda (aproxima-se por trás)" },
            { "PERTO DE UM GUARDA", "Eliminação automática (frente, lado ou costas)" },
            { "P / ESC", "Pausa" },
            { "F1", "Mostrar / esconder o painel das FSM" },
        };

        private static void DrawControls(Rect body)
        {
            float x = body.x + 40f, y = body.y + 30f, colW = body.width - 80f;
            Widgets.SectionLabel(x, y, colW, "COMANDOS");
            y += 40f;
            int n = Controls.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                float ry = y + i * 54f;
                float kw = Mathf.Max(64f, Ui.TextWidth(Controls[i, 0], 15f, Ui.Font.Mono) + 28f);
                Widgets.KeyCap(new Rect(x, ry, kw, 38f), Controls[i, 0], 15f);
                Ui.Text(new Rect(x + 270f, ry, colW - 270f, 38f), Controls[i, 1], 21f, Ui.TextMain, Ui.Font.Body);
                Ui.HLine(x, ry + 46f, colW, Ui.A(Ui.Line, 0.5f));
            }
            y += n * 54f + 26f;
            Widgets.SectionLabel(x, y, colW, "REGRAS");
            Ui.Text(new Rect(x, y + 32f, colW, 70f),
                "Pela frente ou pelo lado, a faca elimina os guardas normais — o pesado aguenta. Pelas costas é sempre instantâneo. " +
                "Não é possível atacar através de caixas ou paredes. Evita as lanternas e não deixes corpos à vista.",
                19f, Ui.TextDim, Ui.Font.Light, TextAnchor.UpperLeft, 0f, true);
        }

        // =====================================================================  BRIEFING (Preparar)
        private static void DrawBriefing(GameManager gm, float t)
        {
            float total = gm.ReadyDuration;
            float inK = Ui.EaseOut(t / 0.35f);
            float outK = 1f - Ui.EaseInOut((t - (total - 0.45f)) / 0.45f);
            float a = Mathf.Min(inK, outK);

            // Saltar o briefing (clique / Enter / Espaço)
            if (t > 0.6f && t < total - 0.5f && (Ui.MouseReleased || Nav.ConsumeUnfocusedActivate())) gm.SkipBriefing();

            // Barras de cinema e escurecimento à esquerda
            float bar = 80f * a;
            Ui.Fill(new Rect(0, 0, Ui.W, bar), Ui.Black);
            Ui.Fill(new Rect(0, Ui.H - bar, Ui.W, bar), Ui.Black);
            Ui.Tex(new Rect(0, 0, Ui.W * 0.75f, Ui.H), Ui.HGradient, Ui.A(Ui.Black, 0.9f * a));

            Ui.Alpha = a;
            float x = Lx;
            float slide = (1f - inK) * 40f;
            var level = gm.Level;
            var mission = Mission.MissionManager.Instance;
            var def = mission != null ? mission.Def : null;

            Ui.Text(new Rect(x, 120f, 900f, 22f), $"// BRIEFING DA OPERAÇÃO  ·  FASE {gm.LevelIndex / 2 + 1}: {LevelData.TierName(gm.LevelIndex)}", 15f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleLeft, 3f);
            string codename = def != null && !string.IsNullOrEmpty(def.codename) ? def.codename : level.Name.ToUpperInvariant();
            Ui.Text(new Rect(x + slide, 148f, 1200f, 40f), $"OPERAÇÃO {gm.LevelIndex + 1:00}  ·  {level.Name.ToUpperInvariant()}", 26f, Ui.TextDim, Ui.Font.Display, TextAnchor.MiddleLeft, 5f);
            Ui.Text(new Rect(x + slide * 1.6f, 180f, 1400f, 110f), codename, 96f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 8f);
            Ui.Fill(new Rect(x, 296f, 120f * inK, 4f), Ui.Accent);

            float lw = Mathf.Min(1180f, Ui.W - x - 120f);
            float y = 318f;
            Label(x, y, "LOCALIZAÇÃO");
            Ui.Text(new Rect(x + 170f, y - 4f, lw - 170f, 30f), level.Location, 22f, Ui.TextMain, Ui.Font.Body);
            y += 40f;
            Label(x, y, "DESCRIÇÃO");
            string info = def != null && !string.IsNullOrEmpty(def.briefing) ? def.briefing : level.Hint;
            Ui.Text(new Rect(x + 170f, y - 4f, lw - 170f, 80f), info, 20f, Ui.TextDim, Ui.Font.Light, TextAnchor.UpperLeft, 0f, true);
            y += 92f;

            // Objetivo principal + lista de objetivos (obrigatórios à esquerda, secundários à direita)
            float colW = (lw - 170f) * 0.56f;
            Label(x, y, "OBJETIVOS");
            float oy = y - 4f, sy = y - 4f;
            int n = 0;
            if (mission != null)
            {
                foreach (var o in mission.Objectives)
                {
                    if (o.Optional) continue;
                    string title = o.Revealed ? o.Title : "Objetivo por descobrir durante a operação";
                    Ui.Text(new Rect(x + 170f, oy, 34f, 28f), $"{++n:00}", 14f, n == 1 ? Ui.Accent : Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft);
                    Ui.Text(new Rect(x + 204f, oy, colW - 40f, 28f), title, n == 1 ? 22f : 19f, o.Revealed ? (n == 1 ? Ui.TextMain : Ui.TextDim) : Ui.TextFaint, n == 1 ? Ui.Font.Body : Ui.Font.Light);
                    oy += n == 1 ? 34f : 28f;
                }
                float sx = x + 170f + colW + 30f;
                Ui.Text(new Rect(sx, sy, 300f, 20f), "SECUNDÁRIOS", 13f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
                sy += 26f;
                foreach (var o in mission.Objectives)
                {
                    if (!o.Optional) continue;
                    Ui.Fill(new Rect(sx, sy + 11f, 6f, 6f), Ui.A(Ui.TextDim, 0.9f));
                    Ui.Text(new Rect(sx + 16f, sy, lw - (sx - x) - 16f, 28f), o.Title, 18f, Ui.TextDim, Ui.Font.Light);
                    sy += 28f;
                }
            }
            if (n == 0) Ui.Text(new Rect(x + 170f, oy, 900f, 28f), $"Elimina os {gm.TotalEnemies} alvos sem seres apanhado.", 22f, Ui.TextMain, Ui.Font.Body);

            // Rodapé: dica + saltar
            Ui.Text(new Rect(x, Ui.H - bar - 46f, lw, 24f), "DICA  ·  " + level.Hint, 15f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 1f);
            float remaining = Mathf.Max(0f, total - t);
            Ui.Text(new Rect(Ui.W - Lx - 500f, Ui.H - bar - 46f, 500f, 24f), $"CLIQUE OU ENTER PARA COMEÇAR  ·  {remaining:0}s", 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleRight, 2f);
            Ui.Alpha = 1f;
            Ui.Atmosphere(0.04f, 1f, 0f);
        }

        private static void Label(float x, float y, string text) =>
            Ui.Text(new Rect(x, y, 170f, 20f), text, 13f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
        // =====================================================================  PAUSA
        private void DrawPauseState(GameManager gm, float since, float exitAlpha)
        {
            DrawBackdrop(new Color(0.02f, 0.025f, 0.03f, 0.62f));
            Ui.Tex(new Rect(0, 0, Ui.W * 0.6f, Ui.H), Ui.HGradient, Ui.A(Ui.Black, 0.6f));
            PageMotion(since, exitAlpha);
            if (_page == Page.Settings) DrawSettings(since, true);
            else DrawPauseRoot(gm, since);
            ResetMotion();
            DrawTopBar(gm);
            Ui.Atmosphere(0.04f, 1f, 0.8f);
        }

        private void DrawPauseRoot(GameManager gm, float since)
        {
            float x = Lx;
            Ui.Text(new Rect(x, 200f, 600f, 22f), "// OPERAÇÃO SUSPENSA", 15f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleLeft, 3f);
            Ui.Text(new Rect(x - 4f, 226f, 900f, 120f), "PAUSA", 120f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 16f);
            Ui.Text(new Rect(x, 346f, 900f, 30f), $"OPERAÇÃO {gm.LevelIndex + 1:00} — {gm.Level.Name.ToUpperInvariant()}", 22f, Ui.TextDim, Ui.Font.Display, TextAnchor.MiddleLeft, 3f);

            // Situação atual
            float sy = 400f;
            Widgets.SectionLabel(x, sy, 560f, "SITUAÇÃO");
            string zone = GuardSquad.ZoneAlert == 0 ? "CALMA" : GuardSquad.ZoneAlert == 1 ? "EM ALERTA" : GuardSquad.ZoneAlert == 2 ? "ELEVADO" : "MÁXIMO";
            Mini(x, sy + 30f, "TEMPO", FormatTime(gm.PlayTime));
            Mini(x + 150f, sy + 30f, "ALVOS", $"{gm.EnemiesKilled}/{gm.TotalEnemies}");
            Mini(x + 280f, sy + 30f, "DIAMANTES", $"{gm.GemsCollected}/{gm.TotalGems}");
            Mini(x + 430f, sy + 30f, "ZONA", zone, GuardSquad.ZoneAlert > 0 ? Ui.Accent : Ui.TextMain);

            float bw = Mathf.Min(560f, Ui.W * 0.36f), bh = 72f, gap = 12f, y = 520f;
            string[] labels = { "CONTINUAR", "REINICIAR NÍVEL", "DEFINIÇÕES", "MENU PRINCIPAL" };
            string[] subs = { "VOLTAR À OPERAÇÃO", "RECOMEÇAR DO INÍCIO", "ÁUDIO · GRÁFICOS · CONTROLOS", "ABANDONAR A OPERAÇÃO" };
            for (int i = 0; i < labels.Length; i++)
            {
                float k = Ui.Enter(since, i + 1);
                var oldA = Ui.Alpha;
                Ui.Alpha = oldA * k;
                bool clicked = Widgets.Button("pause/" + i, new Rect(x + (1f - k) * 40f, y + i * (bh + gap), bw, bh), labels[i], subs[i],
                    i == 0 ? Widgets.Kind.Primary : Widgets.Kind.Normal, true, $"0{i + 1}");
                Ui.Alpha = oldA;
                if (!clicked) continue;
                switch (i)
                {
                    case 0: gm.RequestResume(); break;
                    case 1: GameManager.Retry(); break;
                    case 2: _settingsTab = 0; GoTo(Page.Settings); break;
                    case 3: GameManager.GoToMenu(); break;
                }
            }
            DrawNavHints("↑↓ NAVEGAR", "ENTER SELECIONAR", "ESC CONTINUAR");
        }

        private static void Mini(float x, float y, string label, string value, Color? c = null)
        {
            Ui.Text(new Rect(x, y, 200f, 18f), label, 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(x, y + 18f, 200f, 36f), value, 28f, c ?? Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 1f);
        }

        // =====================================================================  VITÓRIA
        private void DrawVictory(GameManager gm, float t)
        {
            var rating = gm.Rating;
            DrawBackdrop(new Color(0.02f, 0.025f, 0.03f, 0.74f));

            // Saltar a animação com um clique / Enter
            if (t < 2.1f && t > 0.2f && (Ui.MouseReleased || Nav.Back))
            {
                _stateStart -= 2.1f - t;
                t = 2.1f;
            }

            float x = Lx;
            float cw = Mathf.Min(1500f, Ui.W - 2f * x);
            float cx = (Ui.W - cw) / 2f;

            // Linha de varrimento de conclusão
            float sweep = Ui.EaseOut(t / 0.6f);
            Ui.Fill(new Rect(cx, 196f, cw * sweep, 2f), Ui.Accent);
            Ui.Tex(new Rect(cx + cw * sweep - 160f, 150f, 320f, 96f), Ui.Glow, Ui.A(Ui.Accent, 0.35f * (1f - sweep)));

            Ui.Alpha = Ui.EaseOut((t - 0.1f) / 0.4f);
            Ui.Text(new Rect(cx, 140f, 800f, 22f), $"// RELATÓRIO  ·  OPERAÇÃO {gm.LevelIndex + 1:00} — {gm.Level.Name.ToUpperInvariant()}", 15f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Alpha = Ui.EaseOut((t - 0.25f) / 0.45f);
            Ui.Offset = new Vector2(0f, (1f - Ui.Alpha) * 20f);
            Ui.Text(new Rect(cx - 4f, 214f, 1400f, 110f), "OPERAÇÃO CONCLUÍDA", 96f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 9f);
            ResetMotion();

            // Estatísticas (contam a partir de zero)
            float c = Ui.EaseOut((t - 0.6f) / 0.9f);
            float sy = 380f;
            Ui.Alpha = Ui.EaseOut((t - 0.5f) / 0.3f);
            Widgets.SectionLabel(cx, sy, cw * 0.5f, "DESEMPENHO");
            Ui.Alpha = 1f;
            StatRow(cx, sy + 40f, cw * 0.5f, Ui.Icon.Target, "ELIMINAÇÕES", $"{Mathf.RoundToInt(gm.EnemiesKilled * c)}/{gm.TotalEnemies}", $"{gm.StealthKills} SILENCIOSAS", t - 0.6f);
            StatRow(cx, sy + 110f, cw * 0.5f, Ui.Icon.Diamond, "DIAMANTES", $"{Mathf.RoundToInt(gm.GemsCollected * c)}/{gm.TotalGems}", rating.AllGems ? "TODOS RECOLHIDOS" : "", t - 0.7f, Ui.Gem);
            StatRow(cx, sy + 180f, cw * 0.5f, Ui.Icon.Clock, "TEMPO", FormatTime(gm.PlayTime * c), LevelManager.LastWasBestTime ? "NOVO RECORDE" : "", t - 0.8f);
            StatRow(cx, sy + 250f, cw * 0.5f, Ui.Icon.Eye, "DETEÇÕES", Mathf.RoundToInt(gm.Detections * c).ToString(), gm.Detections == 0 ? "NUNCA DETETADO" : "", t - 0.9f);
            StatRow(cx, sy + 320f, cw * 0.5f, Ui.Icon.Bars, "PONTUAÇÃO", Mathf.RoundToInt(rating.Score * c).ToString("N0"), "", t - 1.0f);

            // Classificação
            float rx = cx + cw * 0.58f, rw = cw * 0.42f;
            var box = new Rect(rx, sy, 230f, 230f);
            float stamp = Mathf.Clamp01((t - 1.3f) / 0.35f);
            if (stamp > 0f && !_victoryStampPlayed) { _victoryStampPlayed = true; Sfx.Play(Sfx.Stab, 0.6f, 1.4f, 0f); CameraFollow.Shake(0.15f, 0.12f); }
            Ui.Alpha = Ui.EaseOut((t - 0.5f) / 0.3f);
            Ui.Text(new Rect(rx, sy - 4f, 300f, 20f), "// CLASSIFICAÇÃO", 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);
            Ui.Alpha = 1f;
            box.y += 30f;
            Ui.Fill(box, Ui.A(Ui.Panel, 0.9f));
            Ui.Frame(box, Ui.Line);
            if (stamp > 0f)
            {
                float s = Mathf.Lerp(1.7f, 1f, Ui.Back(stamp));
                var inner = new Rect(box.center.x - box.width * 0.5f * s, box.center.y - box.height * 0.5f * s, box.width * s, box.height * s);
                Ui.Alpha = Mathf.Clamp01(stamp * 2f);
                bool isS = rating.Rank == "S";
                Ui.Brackets(inner, isS ? Ui.Accent : Ui.TextMain, 30f, 3f);
                Ui.Text(inner, rating.Rank, 170f * s, isS ? Ui.Accent : Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleCenter);
                Ui.Alpha = 1f;
                float flash = 1f - Mathf.Clamp01((t - 1.3f - 0.35f) / 0.3f);
                if (stamp >= 1f && flash > 0f) Ui.Fill(box, new Color(1, 1, 1, 0.25f * flash));
            }

            // Estrelas uma a uma (à direita da nota)
            float starX = box.xMax + 30f;
            for (int i = 0; i < 3; i++)
            {
                float st = t - (1.75f + i * 0.2f);
                bool on = i < rating.Stars;
                if (st >= 0f && on && _victoryStarsPlayed <= i) { _victoryStarsPlayed = i + 1; Sfx.Play(Sfx.Pickup, 0.45f, 1f + i * 0.12f, 0f); }
                float k = Ui.Back(Mathf.Clamp01(st / 0.3f));
                float size = 46f * (st >= 0f ? k : 1f);
                var sr = new Rect(starX + i * 62f + 23f - size / 2f, box.y + 20f + 23f - size / 2f, size, size);
                Ui.IconAt(sr, on && st >= 0f ? Ui.Icon.Star : Ui.Icon.StarOutline, on && st >= 0f ? Ui.Accent : Ui.A(Ui.TextFaint, 0.8f));
            }
            Ui.Alpha = Ui.EaseOut((t - 1.6f) / 0.4f);
            Ui.Text(new Rect(starX, box.y + 84f, 200f, 20f), $"{rating.Stars}/3 ESTRELAS", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            if (LevelManager.LastWasBestRank)
                Widgets.Chip(new Rect(starX, box.y + 116f, 190f, 28f), "NOVA MELHOR NOTA", Ui.Accent, true);
            // Objetivos das estrelas (por baixo da nota)
            Objective(rx, box.yMax + 22f, true, "Cumprir a missão");
            Objective(rx, box.yMax + 56f, rating.AllOptional, rating.OptionalTotal > 0 ? $"Objetivos opcionais ({rating.OptionalDone}/{rating.OptionalTotal})" : "Recolher todos os diamantes");
            Objective(rx, box.yMax + 90f, rating.Undetected, "Nunca ser detetado");
            Ui.Alpha = 1f;

            // Botões (larguras proporcionais à coluna → cabem em qualquer formato de ecrã)
            float bk = Ui.EaseOut((t - 2.0f) / 0.4f);
            if (bk <= 0f)
            {
                DrawNavHints("CLIQUE SALTAR");
                Ui.Atmosphere(0.04f, 1f, 0.8f);
                return;
            }
            Ui.Alpha = bk;
            float by = Mathf.Min(Ui.H - 190f, box.yMax + 146f);
            float bw = Mathf.Min(rw, 640f);
            if (LevelManager.HasNext)
            {
                float nw = bw * 0.62f;
                if (Widgets.Button("victory/next", new Rect(rx, by, nw, 80f), "PRÓXIMA OPERAÇÃO", $"OP {gm.LevelIndex + 2:00} — {LevelData.All[gm.LevelIndex + 1].Name.ToUpperInvariant()}", Widgets.Kind.Primary)) GameManager.NextLevel();
                if (Widgets.Button("victory/retry", new Rect(rx + nw + 14f, by, bw - nw - 14f, 80f), "REPETIR", "MELHORAR NOTA")) GameManager.Retry();
            }
            else
            {
                Ui.Text(new Rect(rx, by - 50f, bw, 40f), "CAMPANHA CONCLUÍDA", 30f, Ui.Accent, Ui.Font.Display, TextAnchor.MiddleLeft, 4f);
                if (Widgets.Button("victory/retry", new Rect(rx, by, bw, 80f), "REPETIR", "MELHORAR NOTA", Widgets.Kind.Primary)) GameManager.Retry();
            }
            if (Widgets.Button("victory/menu", new Rect(rx, by + 94f, bw, 56f), "MENU PRINCIPAL", null, Widgets.Kind.Normal, true, null, 20f)) GameManager.GoToMenu();
            Ui.Alpha = 1f;
            DrawNavHints("↑↓ NAVEGAR", "ENTER SELECIONAR");
            Ui.Atmosphere(0.04f, 1f, 0.8f);
        }

        private static void StatRow(float x, float y, float w, Ui.Icon icon, string label, string value, string note, float t, Color? iconColor = null)
        {
            float k = Ui.EaseOut(t / 0.35f);
            if (k <= 0f) return;
            Ui.Alpha = k;
            Ui.Offset = new Vector2((1f - k) * 24f, 0f);
            Ui.IconAt(new Rect(x, y + 14f, 26f, 26f), icon, iconColor ?? Ui.TextDim);
            Ui.Text(new Rect(x + 46f, y + 4f, 300f, 20f), label, 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(x + 46f, y + 22f, 300f, 40f), value, 36f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 1.5f);
            if (!string.IsNullOrEmpty(note)) Ui.Text(new Rect(x + w - 300f, y + 22f, 290f, 40f), note, 14f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleRight, 1.5f);
            Ui.HLine(x, y + 64f, w, Ui.A(Ui.Line, 0.7f));
            ResetMotion();
        }

        private static void Objective(float x, float y, bool done, string text)
        {
            Ui.IconAt(new Rect(x, y + 4f, 20f, 20f), done ? Ui.Icon.Check : Ui.Icon.StarOutline, done ? Ui.Accent : Ui.TextFaint);
            Ui.Text(new Rect(x + 32f, y, 400f, 28f), text, 19f, done ? Ui.TextMain : Ui.TextFaint, Ui.Font.Body);
        }

        // =====================================================================  DERROTA
        private static readonly string[] Tips =
        {
            "Os guardas veem-te ao perto mesmo no escuro — usa as caixas ALTAS para quebrar a linha de visão.",
            "Um corpo à vista faz subir o alerta da zona. Elimina longe dos percursos dos outros guardas.",
            "O medidor por cima do guarda mostra se te está a ver. Recua antes de ficar vermelho.",
            "Pelas costas a eliminação é sempre instantânea — até o guarda pesado cai.",
            "Clica num guarda para o perseguir: o jogador tenta chegar por trás dele.",
        };

        private void DrawDefeat(GameManager gm, float t)
        {
            DrawBackdrop(new Color(0.03f, 0.01f, 0.012f, 0.72f));
            Ui.Fill(new Rect(0, 0, Ui.W, Ui.H), Ui.A(Ui.AccentDim, 0.18f));

            // Interferência no sinal (primeiros instantes)
            float glitch = 1f - Mathf.Clamp01(t / 0.8f);
            if (glitch > 0f)
            {
                var rng = new System.Random(Mathf.FloorToInt(Ui.T * 30f));
                for (int i = 0; i < 7; i++)
                {
                    float gy = (float)rng.NextDouble() * Ui.H, gh = 2f + (float)rng.NextDouble() * 18f;
                    Ui.Fill(new Rect(0, gy, Ui.W, gh), Ui.A(i % 2 == 0 ? Ui.Accent : Ui.TextMain, 0.08f * glitch));
                }
            }

            float cx = Ui.W / 2f;
            Ui.Alpha = Ui.EaseOut(t / 0.4f);
            bool blink = Mathf.Repeat(Ui.T, 0.9f) < 0.6f;
            if (blink) Ui.Fill(new Rect(cx - 96f, 251f, 10f, 10f), Ui.Accent);
            Ui.Text(new Rect(cx - 80f, 244f, 200f, 24f), "SINAL PERDIDO", 15f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleLeft, 3f);
            Ui.Alpha = Ui.EaseOut((t - 0.15f) / 0.45f);
            Ui.Offset = new Vector2(glitch * 6f * Mathf.Sin(Ui.T * 90f), 0f);
            Ui.Text(new Rect(0, 280f, Ui.W, 120f), "OPERAÇÃO FALHADA", 104f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleCenter, 10f);
            ResetMotion();
            Ui.Alpha = Ui.EaseOut((t - 0.35f) / 0.4f);
            Ui.Text(new Rect(0, 404f, Ui.W, 36f), "Foste neutralizado. A operação foi comprometida.", 26f, Ui.TextDim, Ui.Font.Light, TextAnchor.MiddleCenter);

            // Resumo
            float sw = 640f, sx = cx - sw / 2f, sy = 476f;
            Ui.HLine(sx, sy, sw, Ui.Line);
            Ui.HLine(sx, sy + 92f, sw, Ui.Line);
            Mini(sx + 30f, sy + 20f, "ALVOS ELIMINADOS", $"{gm.EnemiesKilled}/{gm.TotalEnemies}");
            Mini(sx + 260f, sy + 20f, "TEMPO", FormatTime(gm.PlayTime));
            Mini(sx + 430f, sy + 20f, "DETEÇÕES", gm.Detections.ToString(), gm.Detections > 0 ? Ui.Accent : Ui.TextMain);

            string tip = Tips[(gm.LevelIndex + gm.Detections + gm.EnemiesKilled) % Tips.Length];
            Ui.Text(new Rect(cx - 520f, sy + 118f, 1040f, 22f), "DICA", 13f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleCenter, 3f);
            Ui.Text(new Rect(cx - 520f, sy + 140f, 1040f, 34f), tip, 20f, Ui.TextDim, Ui.Font.Light, TextAnchor.MiddleCenter);
            Ui.Alpha = 1f;

            float bk = Ui.EaseOut((t - 0.7f) / 0.4f);
            if (bk > 0f)
            {
                Ui.Alpha = bk;
                float by = sy + 210f + (1f - bk) * 20f;
                if (Widgets.Button("defeat/retry", new Rect(cx - 330f, by, 400f, 80f), "TENTAR NOVAMENTE", $"OPERAÇÃO {gm.LevelIndex + 1:00}", Widgets.Kind.Primary)) GameManager.Retry();
                if (Widgets.Button("defeat/menu", new Rect(cx + 86f, by, 244f, 80f), "MENU", "PRINCIPAL")) GameManager.GoToMenu();
                Ui.Alpha = 1f;
            }
            DrawNavHints("↑↓ NAVEGAR", "ENTER SELECIONAR");
            Ui.Atmosphere(0.06f, 1f, 0.85f);
        }
    }
}
