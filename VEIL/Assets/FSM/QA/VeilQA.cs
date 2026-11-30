#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AulaFSM.Enemy;
using AulaFSM.Player;
using UnityEngine;
using UnityEngine.AI;

namespace AulaFSM.QA
{
    /// <summary>
    /// Validação automática (só em builds de desenvolvimento / Editor), ativada com o argumento "-veilqa".
    /// Percorre os 5 níveis e mede de forma objetiva:
    ///  - colisores das caixas vs. geometria visual, NavMesh por cima/dentro de obstáculos;
    ///  - trajetórias reais do jogador (chega? fica preso? entra nas caixas? sobe para cima delas?);
    ///  - regras de eliminação (frente, costas, alcance, através de caixas) e eliminações reais.
    /// Escreve um relatório em texto (e capturas de ecrã, se pedidas) na pasta indicada em "-veilqaout".
    /// </summary>
    public partial class VeilQA : MonoBehaviour
    {
        private static VeilQA _instance;
        private readonly StringBuilder _report = new StringBuilder();
        private string _outDir;
        private int _failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            var args = System.Environment.GetCommandLineArgs();
            if (_instance != null || System.Array.IndexOf(args, "-veilqa") < 0) return;
            var go = new GameObject("VeilQA");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VeilQA>();
            int i = System.Array.IndexOf(args, "-veilqaout");
            _instance._outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Application.persistentDataPath;
            Directory.CreateDirectory(_instance._outDir);
        }

        private IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 240;
            Application.runInBackground = true; // continua mesmo sem foco na janela
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None); // o log das FSM é muito verboso
            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            // Sem janela (-batchmode) não há teclado nem rato: criar dispositivos virtuais para os testes os usarem
            if (UnityEngine.InputSystem.Keyboard.current == null) UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            if (UnityEngine.InputSystem.Mouse.current == null) UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            Log($"VEIL QA — {System.DateTime.Now:yyyy-MM-dd HH:mm}  ecrã {Screen.width}x{Screen.height}");
            SavePrefs(); // o progresso/definições do jogador são repostos no fim

            var args = System.Environment.GetCommandLineArgs();
            bool all = System.Array.IndexOf(args, "-qaonly") < 0;
            bool Want(string part) => all || System.Array.IndexOf(args, "-qa" + part) >= 0;

            StartCoroutine(RecordAnimatorStates());
            if (Want("move"))
                for (int level = 0; level < LevelManager.Count; level++)
                    yield return LevelAudit(level);
            if (Want("kill")) yield return KillAudit();
            if (Want("guards")) yield return GuardAudit();
            if (Want("mission")) yield return MissionAudit();
            if (Want("gems")) yield return GemAudit();
            if (Want("anim")) yield return AnimAudit();
            if (Want("perf")) yield return PerfAudit();
            if (Want("menu") && !Application.isBatchMode) yield return MenuAudit();   // sem ecrã não há IMGUI para clicar
            if (Want("anim") && Want("kill") && Want("mission")) yield return AnimCoverage();

            RestorePrefs();
            Log($"\n=== RESULTADO: {(_failures == 0 ? "OK" : _failures + " FALHAS")} ===");
            File.WriteAllText(Path.Combine(_outDir, "qa_report.txt"), _report.ToString());
            yield return null;
            Application.Quit(_failures == 0 ? 0 : 1);
        }

        // ================================================================== Utilitários

        private void Log(string line)
        {
            _report.AppendLine(line);
            Debug.Log("[QA] " + line);
        }

        private void Check(bool ok, string what)
        {
            if (!ok) _failures++;
            Log($"  [{(ok ? "OK" : "FALHA")}] {what}");
        }

        private static IEnumerator LoadAndPlay(int level)
        {
            GameManager.LoadLevel(level);
            yield return null;
            float t = 0f;
            while ((GameManager.Instance == null || !GameManager.Instance.IsPlaying) && t < 15f)
            {
                // o briefing pode ser saltado (como o jogador faria com um clique)
                if (GameManager.Instance != null && GameManager.Instance.StateMachine.CurrentState is GameReadyState && t > 0.8f) GameManager.Instance.SkipBriefing();
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private static List<GameObject> SetGuardsActive(bool active, List<GameObject> previous = null)
        {
            var list = previous ?? new List<GameObject>();
            if (previous == null)
                foreach (var e in Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    list.Add(e.gameObject);
            foreach (var g in list) if (g != null) g.SetActive(active);
            return list;
        }

        private static void Teleport(PlayerController p, Vector3 pos)
        {
            p.Controller.enabled = false;
            p.transform.position = pos;
            p.Controller.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>Obstáculo do cenário: qualquer colisor que não seja chão, jogador ou guarda (caixas, paredes, mobiliário, portas).</summary>
        private static bool IsObstacle(Collider c) => c != null && c.enabled && !c.isTrigger && c.name != "Floor" && !EnemyAI.IsGuardCollider(c) && c.GetComponentInParent<PlayerController>() == null;

        private static Vector3 RandomNavPoint()
        {
            var tri = NavMesh.CalculateTriangulation();
            int t = Random.Range(0, tri.indices.Length / 3);
            Vector3 a = tri.vertices[tri.indices[t * 3]], b = tri.vertices[tri.indices[t * 3 + 1]], c = tri.vertices[tri.indices[t * 3 + 2]];
            float r1 = Random.value, r2 = Random.value;
            if (r1 + r2 > 1f) { r1 = 1f - r1; r2 = 1f - r2; }
            return a + (b - a) * r1 + (c - a) * r2;
        }

        // ================================================================== Colisões + trajetórias

        private IEnumerator LevelAudit(int level)
        {
            yield return LoadAndPlay(level);
            var gm = GameManager.Instance;
            Log($"\n=== Nível {level + 1} — {gm.Level.Name} ===");
            var player = gm.Player;
            player.Health.SetInvulnerable(1e6f);
            var guards = SetGuardsActive(false);
            Random.InitState(1234 + level);

            AuditCrates();
            AuditNavMesh();
            Time.timeScale = 3f; // acelera as trajetórias (o movimento usa Time.deltaTime, por isso o resultado é o mesmo)

            // --- Trajetórias aleatórias
            var stats = new MoveStats();
            for (int i = 0; i < 22; i++)
            {
                Vector3 a = RandomNavPoint(), b = RandomNavPoint();
                if (Vector3.Distance(a, b) < 6f) { i--; continue; }
                yield return Walk(player, a, b, false, stats);
            }
            // --- Destinos clicados em cima de caixas (o caminho tem de parar ao lado, sem empurrar)
            var crates = new List<Transform>();
            foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)) if (c.name == "Crate") crates.Add(c.transform);
            for (int i = 0; i < 6 && crates.Count > 0; i++)
                yield return Walk(player, RandomNavPoint(), crates[Random.Range(0, crates.Count)].position, false, stats);
            // --- Empurrado por um tiro a meio do caminho (knockback contra as caixas)
            for (int i = 0; i < 6; i++)
            {
                Vector3 a = RandomNavPoint(), b = RandomNavPoint();
                if (Vector3.Distance(a, b) < 6f) { i--; continue; }
                yield return Walk(player, a, b, true, stats);
            }
            Time.timeScale = 1f;
            stats.Report(this);
            SetGuardsActive(true, guards);
        }

        private void AuditCrates()
        {
            int crates = 0, noCollider = 0, mismatch = 0, trigger = 0;
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var r in renderers)
            {
                if (r.name != "Crate") continue;
                crates++;
                var col = r.GetComponent<Collider>();
                if (col == null || !col.enabled)
                {
                    // Só as caixas de CIMA das pilhas (B) podem não ter colisor: estão a 2 m do chão
                    if (r.bounds.min.y < 1.9f) { noCollider++; Log($"    caixa sem colisor no chão em {r.transform.position}"); }
                    continue;
                }
                if (col.isTrigger) { trigger++; Log($"    caixa com colisor 'trigger' em {r.transform.position}"); }
                var rb = r.bounds; var cb = col.bounds;
                if (Vector3.Distance(rb.min, cb.min) > 0.03f || Vector3.Distance(rb.max, cb.max) > 0.03f)
                {
                    mismatch++;
                    Log($"    colisor ≠ visual em {r.transform.position}: visual {rb.size} colisor {cb.size}");
                }
            }
            Check(noCollider == 0 && trigger == 0 && mismatch == 0,
                $"Caixas: {crates} verificadas — sem colisor no chão {noCollider}, trigger {trigger}, colisor≠visual {mismatch}");
        }

        private void AuditNavMesh()
        {
            var tri = NavMesh.CalculateTriangulation();
            int high = 0, inside = 0;
            var cols = new Collider[8];
            for (int t = 0; t < tri.indices.Length / 3; t++)
            {
                Vector3 c = (tri.vertices[tri.indices[t * 3]] + tri.vertices[tri.indices[t * 3 + 1]] + tri.vertices[tri.indices[t * 3 + 2]]) / 3f;
                if (c.y > 0.2f) { high++; continue; }
                int n = Physics.OverlapCapsuleNonAlloc(c + Vector3.up * 0.5f, c + Vector3.up * 1.5f, 0.44f, cols, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (IsObstacle(cols[i])) { inside++; break; }
            }
            Check(high == 0 && inside == 0,
                $"NavMesh: {tri.indices.Length / 3} triângulos — por cima de obstáculos {high}, onde o jogador não cabe {inside}");
        }

        private class MoveStats
        {
            public int Trials, Arrived, Stopped, Penetrations, Climbs, LongStalls, Repaths;
            public float WorstPenetration, WorstStall;
            public readonly List<string> Details = new List<string>();

            public void Report(VeilQA qa)
            {
                qa.Check(Arrived == Trials,
                    $"Trajetórias: {Arrived}/{Trials} chegaram ao destino (paradas antes: {Stopped})");
                qa.Check(Penetrations == 0, $"Sem entrar nas caixas/muros: {Penetrations} trajetórias com penetração (pior {WorstPenetration:0.000} m)");
                qa.Check(Climbs == 0, $"Sem subir para cima de obstáculos: {Climbs}");
                qa.Check(LongStalls == 0, $"Sem ficar preso: {LongStalls} bloqueios > 0,3 s (pior {WorstStall:0.00} s)");
                foreach (var d in Details) qa.Log("    " + d);
            }
        }

        private IEnumerator Walk(PlayerController p, Vector3 from, Vector3 to, bool knockback, MoveStats stats)
        {
            Teleport(p, from);
            yield return null;
            if (!p.SetDestination(to)) yield break;
            stats.Trials++;
            Vector3 goal = p.Destination;
            var cols = new Collider[8];
            float maxPen = 0f, stall = 0f, worstStall = 0f, maxY = 0f, t = 0f;
            bool hit = false;
            Vector3 last = p.transform.position;
            float pathLen = 0f;
            var corners = p.PathCorners;
            for (int i = 1; i < corners.Length; i++) pathLen += Vector3.Distance(corners[i - 1], corners[i]);
            float timeout = pathLen / p.moveSpeed * 2.5f + 3f;

            while (t < timeout)
            {
                yield return null;
                float dt = Time.deltaTime;
                t += dt;
                if (knockback && !hit && t > 0.6f)
                {
                    hit = true;
                    p.Health.SetInvulnerable(0f);
                    Vector3 src = p.transform.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * 3f;
                    var h = p.Health;
                    typeof(Health).GetField("_invulnerableUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(h, 0f);
                    h.TakeDamage(1f, src);
                    h.Heal(100f);
                }
                if (!knockback || t > 1.2f) p.Health.SetInvulnerable(1e6f);

                Vector3 pos = p.transform.position;
                if (pos.y > 0.25f && maxY <= 0.25f)
                {
                    // Diagnóstico: o que está debaixo / encostado ao jogador quando sobe
                    string under = Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, out var dh, 2f, ~0, QueryTriggerInteraction.Ignore)
                        ? $"{dh.collider.name} (topo y={dh.collider.bounds.max.y:0.00}, normal {dh.normal:F2})" : "nada";
                    var touching = new List<string>();
                    foreach (var c in Physics.OverlapSphere(pos + Vector3.up * 0.45f, 0.6f, ~0, QueryTriggerInteraction.Ignore))
                        if (c.GetComponentInParent<PlayerController>() == null) touching.Add($"{c.name}[{c.GetType().Name} {c.bounds.size:F2} rot {c.transform.eulerAngles.y:0}]");
                    stats.Details.Add($"  ↳ subida em {pos:F2}, estado {p.StateMachine.CurrentState.Name}, debaixo: {under}; encostado a: {string.Join(", ", touching)}");
                }
                maxY = Mathf.Max(maxY, pos.y);
                // Penetração real da cápsula do CharacterController nos obstáculos
                var cc = p.Controller;
                Vector3 c0 = pos + cc.center + Vector3.up * (cc.height * 0.5f - cc.radius);
                Vector3 c1 = pos + cc.center - Vector3.up * (cc.height * 0.5f - cc.radius);
                int n = Physics.OverlapCapsuleNonAlloc(c0, c1, cc.radius, cols, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (!IsObstacle(cols[i])) continue;
                    if (Physics.ComputePenetration(cc, pos, p.transform.rotation, cols[i], cols[i].transform.position, cols[i].transform.rotation, out _, out float d))
                        maxPen = Mathf.Max(maxPen, d);
                }
                // Bloqueio: em "Andar" mas quase sem sair do sítio
                bool moving = p.StateMachine.CurrentState is PlayerMoveState;
                float moved = new Vector3(pos.x - last.x, 0f, pos.z - last.z).magnitude;
                if (moving && dt > 0f && moved < p.moveSpeed * dt * 0.2f) { stall += dt; worstStall = Mathf.Max(worstStall, stall); }
                else stall = 0f;
                last = pos;
                if (!p.HasMoveInput && !(p.StateMachine.CurrentState is PlayerHurtState)) break;
            }

            float remaining = Vector3.Distance(new Vector3(p.transform.position.x, 0f, p.transform.position.z), new Vector3(goal.x, 0f, goal.z));
            // Também conta chegar ao ponto PEDIDO: o caminho inicial pode terminar noutro ponto (parcial) e um
            // recálculo a meio (ex.: depois de um desvio) leva o jogador exatamente onde se clicou.
            float toRequested = Vector3.Distance(new Vector3(p.transform.position.x, 0f, p.transform.position.z), new Vector3(to.x, 0f, to.z));
            bool arrived = remaining < 0.8f || toRequested < 0.8f;
            if (arrived) stats.Arrived++;
            else
            {
                stats.Stopped++;
                stats.Details.Add($"não chegou: {from:F1} → {to:F1} (destino {goal:F1}), parou em {p.transform.position:F1} a {remaining:0.0} m{(knockback ? " [empurrado]" : "")}");
            }
            if (maxPen > 0.01f) { stats.Penetrations++; stats.WorstPenetration = Mathf.Max(stats.WorstPenetration, maxPen); }
            if (maxY > 0.25f) { stats.Climbs++; stats.Details.Add($"subiu para y={maxY:0.00}: {from:F1} → {to:F1}"); }
            if (worstStall > 0.3f)
            {
                stats.LongStalls++;
                stats.Details.Add($"bloqueado {worstStall:0.00} s: {from:F1} → {to:F1}{(knockback ? " [empurrado]" : "")}");
            }
            stats.WorstStall = Mathf.Max(stats.WorstStall, worstStall);
            p.ClearPath();
        }

        // ================================================================== Eliminações

        private IEnumerator KillAudit()
        {
            yield return LoadAndPlay(0);
            var gm = GameManager.Instance;
            var player = gm.Player;
            player.Health.SetInvulnerable(1e6f);
            Log("\n=== Eliminações (nível 1) ===");

            var guard = EnemyAI.All[0];
            var other = EnemyAI.All[1];
            other.gameObject.SetActive(false);

            // Ponto aberto: sem obstáculos num raio de 3 m
            Vector3 open = Vector3.zero;
            for (int i = 0; i < 400; i++)
            {
                Vector3 p = RandomNavPoint();
                if (!Physics.CheckSphere(p + Vector3.up * 1f, 3.2f, ~0, QueryTriggerInteraction.Ignore)) { open = p; break; }
                var hits = Physics.OverlapSphere(p + Vector3.up, 3.2f, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                foreach (var h in hits) if (IsObstacle(h)) { blocked = true; break; }
                if (!blocked) { open = p; break; }
            }

            guard.Agent.Warp(open);
            guard.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            Vector3 f = Vector3.forward, r = Vector3.right;
            float range = player.killRange;

            bool Test(Vector3 pos, float tol, out bool behind)
            {
                Teleport(player, pos);
                guard.transform.rotation = Quaternion.LookRotation(Vector3.forward);
                return guard.CanBeAssassinatedBy(player.transform.position, range, tol, out behind);
            }

            Check(Test(open + f * 1.5f, 0f, out bool b1) && !b1, "Pela FRENTE a 1,5 m → permitido (dano da faca)");
            Check(Test(open - f * 1.5f, 0f, out bool b2) && b2, "Pelas COSTAS a 1,5 m → permitido (instantâneo)");
            Check(Test(open + r * 1.5f, 0f, out bool b3) && !b3, "Pelo LADO a 1,5 m → permitido");
            Check(!Test(open + f * 2.2f, 0f, out _), "Pela frente a 2,2 m (fora do alcance 1,8) → recusado");
            Check(!Test(open - f * 2.2f, 0f, out _), "Pelas costas a 2,2 m (fora do alcance) → recusado");
            Check(Test(open + f * 2.2f, player.hitValidationTolerance, out _), "Revalidação no golpe com tolerância 0,6 a 2,2 m → permitido");
            Check(!Test(open + f * 2.6f, player.hitValidationTolerance, out _), "Revalidação a 2,6 m → recusado");

            // Através de caixas (alta e baixa): com alcance largo para isolar a regra da linha livre
            foreach (bool low in new[] { false, true })
            {
                BoxCollider crate = null;
                foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
                    if (c.name == "Crate" && (low ? c.bounds.size.y < 1f : c.bounds.size.y > 1.4f)) { crate = c; break; }
                if (crate == null) { Log($"  (sem caixa {(low ? "baixa" : "alta")} neste nível)"); continue; }
                Vector3 cp = crate.bounds.center; cp.y = 0f;
                float half = crate.bounds.extents.x;
                guard.Agent.Warp(cp + Vector3.right * (half + 0.65f));
                Teleport(player, cp - Vector3.right * (half + 0.65f));
                bool through = guard.CanBeAssassinatedBy(player.transform.position, 6f, 0f, out _);
                Check(!through, $"Através de uma caixa {(low ? "BAIXA (0,75 m)" : "ALTA")} com alcance largo → recusado");
                // Controlo: a mesma distância em campo aberto é permitida (prova que foi a caixa que bloqueou)
                guard.Agent.Warp(open);
                Teleport(player, open + Vector3.forward * (2f * half + 1.3f));
                Check(guard.CanBeAssassinatedBy(player.transform.position, 6f, 0f, out _), "  controlo: mesma distância sem caixa → permitido");
            }
            guard.Agent.Warp(open);

            // --- Eliminação REAL pela frente: o jogador vai direito à cara do guarda
            yield return RealKill(player, guard, open, true);
            other.gameObject.SetActive(true);
            yield return null;
            Vector3 open2 = open + Vector3.right * 0.01f;
            yield return RealKill(player, other, open2, false);
        }

        private IEnumerator RealKill(PlayerController player, EnemyAI guard, Vector3 at, bool front)
        {
            guard.Agent.Warp(at);
            guard.patrolPoints = new[] { at };
            guard.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            Vector3 start = at + (front ? Vector3.forward : Vector3.back) * 4f;
            if (NavMesh.SamplePosition(start, out var hit, 2f, NavMesh.AllAreas)) start = hit.position;
            Teleport(player, start);
            float t = 0f;
            while (t < 6f && !guard.Health.IsDead)
            {
                if (!(player.StateMachine.CurrentState is PlayerAttackState)) player.SetDestination(guard.transform.position);
                t += Time.deltaTime;
                yield return null;
            }
            Check(guard.Health.IsDead, $"Eliminação real {(front ? "PELA FRENTE (o guarda vê-o chegar)" : "pelas costas")} em {t:0.0} s");
            if (!guard.Health.IsDead)
                Log($"    diag: guarda {guard.StateMachine.CurrentState?.Name} ({guard.CurrentAlert}) · jogador {player.StateMachine.CurrentState?.Name} · " +
                    $"distância {Vector3.Distance(player.transform.position, guard.transform.position):0.00} m · eliminável={guard.CanBeAssassinatedBy(player.transform.position, player.killRange, 0f, out _)} · " +
                    $"linha de fogo={guard.HasLineOfFire()} · vel. guarda {guard.Agent.velocity.magnitude:0.0}");
            player.ClearPath();
        }
    }
}
#endif
