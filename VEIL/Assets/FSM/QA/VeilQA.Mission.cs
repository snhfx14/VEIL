#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AulaFSM.Enemy;
using AulaFSM.Mission;
using AulaFSM.Player;
using UnityEngine;
using UnityEngine.AI;

namespace AulaFSM.QA
{
    /// <summary>
    /// Validação da campanha: para CADA um dos 10 níveis, um "solver" joga a missão a sério (anda, rouba cartões,
    /// abre portas com cartão ou pelo terminal que as controla, joga o minijogo de hacking, sabota, recolhe e foge)
    /// e confirma que TODOS os objetivos — obrigatórios e opcionais — se conseguem concluir e que o nível termina.
    /// Mais: testes específicos de mecânicas (hacking e interrupções, câmaras, blackout, rádio, portas no NavMesh,
    /// zonas), indicador de movimento e o relatório da curva de dificuldade.
    /// </summary>
    public partial class VeilQA
    {
        private PlayerController P => GameManager.Instance.Player;
        private static MissionManager M => MissionManager.Instance;

        private static T Find<T>(string tag = null) where T : Interactable =>
            Interactable.All.OfType<T>().FirstOrDefault(i => i != null && (tag == null || i.Tag == tag));

        private ObjectiveState Obj(string id) => M.Objectives.FirstOrDefault(o => o.Def.id == id);

        // ================================================================== Ações básicas
        /// <summary>Vai até ao objeto e conclui a interação (no hacking, joga o minijogo com ESPAÇO).</summary>
        private IEnumerator Interact(Interactable it, float timeout = 30f, bool playHack = true)
        {
            if (it == null) yield break;
            P.ApproachInteractable(it);
            float t = 0f;
            while (it != null && !it.Completed && t < timeout)
            {
                if (playHack && P.IsInteracting && P.InteractState.Target is HackTerminal h)
                {
                    bool inside = Mathf.Abs(h.Cursor - h.WindowCenter) < h.WindowWidth * 0.3f;
                    if (inside) yield return PressKey(UnityEngine.InputSystem.Key.Space);
                }
                if (it is SecurityDoor d && d.IsOpen) break;
                if (!P.HasMoveInput && !P.IsInteracting && P.InteractTarget == null && !it.Completed)
                    P.ApproachInteractable(it); // foi empurrado / recusado: volta a pedir
                t += Time.deltaTime;
                yield return null;
            }
        }

        private IEnumerator WalkTo(Vector3 pos, float timeout = 25f, float near = 0.9f)
        {
            P.SetDestination(pos);
            float t = 0f;
            while (t < timeout && Flat(P.transform.position - pos) > near)
            {
                if (!P.HasMoveInput) P.SetDestination(pos);
                t += Time.deltaTime;
                yield return null;
            }
        }

        private static float Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).magnitude;

        private static void KillGuard(EnemyAI e)
        {
            if (e != null && !e.Health.IsDead) e.ReceiveHit(9999f, e.transform.position - e.transform.forward);
        }

        /// <summary>Há caminho completo (no NavMesh atual, com as portas fechadas a bloquear) até perto do ponto?</summary>
        private bool Reachable(Vector3 target)
        {
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(P.transform.position, out var a, 2f, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(target, out var b, 2.6f, NavMesh.AllAreas)) return false;
            return NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        // ================================================================== Solver
        private IEnumerator AcquireCard(string id)
        {
            if (M.HasKeycard(id)) yield break;
            var card = Find<Keycard>(id);
            if (card == null)
            {
                var carrier = EnemyAI.All.FirstOrDefault(e => e.KeycardId == id && !e.Health.IsDead);
                if (carrier != null) { KillGuard(carrier); yield return Wait(0.8f); }
                card = Find<Keycard>(id);
            }
            if (card == null) yield break;
            yield return EnsureReachable(card.transform.position, 0);
            yield return Interact(card);
        }

        private IEnumerator OpenDoorRoutine(SecurityDoor door, int depth)
        {
            if (door == null || door.IsOpen || depth > 4) yield break;
            if (!string.IsNullOrEmpty(door.RequiredKeycard))
            {
                // abre também pelo terminal, se houver um (caminho alternativo) — o cartão é a via principal
                yield return AcquireCard(door.RequiredKeycard);
                if (!M.HasKeycard(door.RequiredKeycard))
                {
                    var alt = Interactable.All.OfType<HackTerminal>().FirstOrDefault(t => t.effect == EffectType.OpenDoors && t.effectTarget == door.Tag && !t.Completed);
                    if (alt != null) { yield return EnsureReachable(alt.transform.position, depth + 1); yield return Interact(alt); }
                    yield break;
                }
                yield return EnsureReachable(door.transform.position, depth + 1);
                yield return Interact(door);
            }
            else
            {
                var term = Interactable.All.OfType<HackTerminal>().FirstOrDefault(t => t.effect == EffectType.OpenDoors && (string.IsNullOrEmpty(t.effectTarget) || t.effectTarget == door.Tag));
                if (term == null || term.Completed) yield break;
                yield return EnsureReachable(term.transform.position, depth + 1);
                yield return Interact(term);
            }
        }

        /// <summary>Se o alvo estiver atrás de portas fechadas, abre as necessárias (cartão ou terminal).</summary>
        private IEnumerator EnsureReachable(Vector3 target, int depth)
        {
            if (Reachable(target) || depth > 4) yield break;
            foreach (var door in Interactable.All.OfType<SecurityDoor>().Where(d => !d.IsOpen).OrderBy(d => Vector3.Distance(d.transform.position, target)).ToList())
            {
                yield return OpenDoorRoutine(door, depth);
                yield return Wait(0.3f);
                if (Reachable(target)) yield break;
            }
        }

        private static bool Matches(Interactable it, ObjectiveState o) =>
            it != null && !it.Completed && it.ObjectiveKind == o.Def.type && (string.IsNullOrEmpty(o.Def.tag) || it.Tag == o.Def.tag);

        private IEnumerator Solve(ObjectiveState o)
        {
            switch (o.Def.type)
            {
                case ObjectiveType.EliminateAll:
                    foreach (var e in EnemyAI.All.ToList()) KillGuard(e);
                    yield return Wait(0.5f);
                    break;
                case ObjectiveType.EliminateTarget:
                    foreach (var e in EnemyAI.All.Where(g => g.TargetTag == o.Def.tag).ToList()) KillGuard(e);
                    yield return Wait(0.5f);
                    break;
                case ObjectiveType.CollectGems:
                    foreach (var gem in Object.FindObjectsByType<Crystal>(FindObjectsSortMode.None).ToList())
                    {
                        if (gem == null) continue;
                        Vector3 gp = gem.transform.position;
                        yield return EnsureReachable(gp, 0);
                        yield return WalkTo(gp, 25f, 0.8f);
                    }
                    break;
                case ObjectiveType.StealKeycard:
                    yield return AcquireCard(o.Def.tag);
                    break;
                case ObjectiveType.OpenDoor:
                    foreach (var d in Interactable.All.OfType<SecurityDoor>().Where(d => !d.IsOpen && (string.IsNullOrEmpty(o.Def.tag) || d.Tag == o.Def.tag)).ToList())
                        yield return OpenDoorRoutine(d, 0);
                    break;
                case ObjectiveType.ReachZone:
                    var room = LevelLayout.Rooms.FirstOrDefault(r => o.Def.tag.Length > 0 && r.Zone == o.Def.tag[0]);
                    yield return EnsureReachable(room.Center, 0);
                    yield return WalkTo(room.Center, 25f, 1.5f);
                    break;
                default:
                    foreach (var it in Interactable.All.Where(i => Matches(i, o)).ToList())
                    {
                        if (it == null || it.Completed) continue;
                        yield return EnsureReachable(it.transform.position, 0);
                        yield return Interact(it);
                    }
                    break;
            }
        }

        private IEnumerator SolveLevel(int index)
        {
            var gm = GameManager.Instance;
            // Guardas: os que têm papel (cartão, alvo) ficam; os outros saem do caminho
            // (se a missão pede para eliminar todos, ficam todos — são eliminados quando esse objetivo chegar)
            bool keepAll = M.Objectives.Any(o => o.Def.type == ObjectiveType.EliminateAll);
            foreach (var e in EnemyAI.All.ToList())
            {
                bool special = !string.IsNullOrEmpty(e.KeycardId) || !string.IsNullOrEmpty(e.TargetTag);
                if (!keepAll && !special) e.gameObject.SetActive(false);
            }
            yield return Wait(0.3f);

            float start = Time.unscaledTime;
            for (int pass = 0; pass < 6; pass++)
            {
                // opcionais primeiro: os obrigatórios podem terminar o nível
                foreach (var o in M.Objectives.OrderBy(x => x.Optional ? 0 : 1).ToList())
                {
                    if (!o.Revealed || o.Done || o.Def.type == ObjectiveType.Extract) continue;
                    if (!GameManager.Instance.IsPlaying) break;
                    yield return Solve(o);
                    if (Time.unscaledTime - start > 240f) break;
                }
                if (M.Objectives.All(o => o.Done || !o.Revealed || o.Def.type == ObjectiveType.Extract)) break;
            }
            var exit = M.Objectives.FirstOrDefault(o => o.Def.type == ObjectiveType.Extract);
            if (exit != null && !exit.Done) yield return Solve(exit);

            foreach (var o in M.Objectives)
                Check(o.Done, $"   {(o.Optional ? "(opcional) " : "")}{o.Title}");
            Check(M.Objectives.All(o => o.Done), $"Nível {index + 1}: todos os objetivos concluídos ({M.Objectives.Count(o => o.Done)}/{M.Objectives.Count}) em {Time.unscaledTime - start:0} s");
            yield return ExpectVictory($"Nível {index + 1}");
        }

        private IEnumerator Level(int index)
        {
            yield return LoadAndPlay(index);
            P.Health.SetInvulnerable(1e6f);
            Time.timeScale = 2f;
            var lv = GameManager.Instance.Level;
            Log($"\n=== Operação {index + 1:00} — {M.Def.codename} · {lv.Name} ({LevelData.TierName(index)}) ===");
        }

        private IEnumerator ExpectVictory(string what)
        {
            float t = 0f;
            while (!(GameManager.Instance.StateMachine.CurrentState is GameVictoryState) && t < 5f) { t += Time.unscaledDeltaTime; yield return null; }
            Time.timeScale = 1f;
            var gm = GameManager.Instance;
            Check(gm.StateMachine.CurrentState is GameVictoryState, $"{what}: nível concluído (vitória) — nota {gm.Rating.Rank}, {gm.Rating.Stars}★");
        }

        // ================================================================== Testes específicos de mecânicas
        private IEnumerator HackAndDoorTests()
        {
            // Nível 3: cofre fechado bloqueia o NavMesh; minijogo; interrupções
            var vault = Find<SecurityDoor>("vault");
            Vector3 inside = Find<IntelItem>().transform.position;
            Check(!Reachable(inside), "Porta fechada bloqueia o caminho no NavMesh (cofre inacessível)");
            yield return Interact(vault, 6f);
            Check(!vault.IsOpen, "Porta sem cartão: ACESSO NEGADO (continua fechada)");

            var term = Find<HackTerminal>("sec");
            P.ApproachInteractable(term);
            float tt = 0f;
            while (!P.IsInteracting && tt < 15f) { tt += Time.deltaTime; yield return null; }
            Check(P.IsInteracting, "Clicar no terminal → o jogador vai até lá e entra no estado Interagir");
            yield return Wait(0.3f);
            yield return Shot("hacking_minijogo");
            while (Mathf.Abs(term.Cursor - term.WindowCenter) < term.WindowWidth) yield return null;
            float missBefore = term.LastMissTime;
            yield return PressKey(UnityEngine.InputSystem.Key.Space);
            Check(term.LastMissTime > missBefore && term.Locked == 0, "Minijogo: fora da janela = erro (faz ruído)");
            float t2 = 0f;
            while (term.Locked < 1 && t2 < 10f)
            {
                if (Mathf.Abs(term.Cursor - term.WindowCenter) < term.WindowWidth * 0.3f) yield return PressKey(UnityEngine.InputSystem.Key.Space);
                t2 += Time.deltaTime; yield return null;
            }
            Check(term.Locked == 1, "Minijogo: dentro da janela tranca um nó");
            P.SetDestination(P.transform.position + Vector3.back * 3f, true);
            yield return Wait(0.3f);
            Check(!P.IsInteracting && term.Locked == 1 && !term.Completed, "Abandonar o terminal interrompe e guarda o progresso");
            P.ApproachInteractable(term);
            tt = 0f;
            while (!P.IsInteracting && tt < 10f) { tt += Time.deltaTime; yield return null; }
            typeof(Health).GetField("_invulnerableUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(P.Health, 0f);
            P.Health.TakeDamage(1f, P.transform.position + Vector3.forward * 3f);
            yield return null; yield return null;
            Check(!P.IsInteracting && P.StateMachine.CurrentState is PlayerHurtState, "Levar um tiro durante o hacking interrompe-o (vulnerável)");
            P.Health.Heal(100f);
            P.Health.SetInvulnerable(1e6f);
            yield return Wait(0.4f);
        }

        private IEnumerator CameraAndBlackoutTests()
        {
            var cam = Interactable.All.OfType<SecurityCamera>().First();
            int zone0 = GuardSquad.ZoneAlert, det0 = GameManager.Instance.Detections;
            bool alarmed = false;
            for (float a = 0f; a < 6f && !alarmed; a += Time.deltaTime)
            {
                var head = cam.HeadPosition;
                Vector3 look = Quaternion.Euler(0f, cam.transform.Find("Head").eulerAngles.y, 0f) * Vector3.forward;
                if (NavMesh.SamplePosition(new Vector3(head.x, 0f, head.z) + look * 4f, out var sh, 1.5f, NavMesh.AllAreas)) Teleport(P, sh.position);
                alarmed = GuardSquad.ZoneAlert > zone0;
                yield return null;
            }
            Check(alarmed && GameManager.Instance.Detections > det0, "Câmara deteta o jogador → alarme (alerta da zona + deteção)");
            yield return Shot("camara_alarme");
        }

        // ================================================================== Percurso pela campanha
        private IEnumerator MissionAudit()
        {
            Log("\n=== CAMPANHA: 10 OPERAÇÕES ===");
            for (int i = 0; i < LevelManager.Count; i++)
            {
                yield return Level(i);
                yield return Wait(0.4f);
                yield return Shot($"op{i + 1:00}_inicio");
                // Início justo: parado no ponto de partida, ninguém (guardas ou câmaras) o deve ver nos primeiros segundos
                int det0 = GameManager.Instance.Detections;
                float maxAware = 0f;
                for (float w = 0f; w < 4f; w += Time.unscaledDeltaTime)
                {
                    foreach (var g in EnemyAI.All) if (g != null) maxAware = Mathf.Max(maxAware, g.Awareness);
                    foreach (var c in Interactable.All.OfType<SecurityCamera>()) maxAware = Mathf.Max(maxAware, c.Awareness);
                    yield return null;
                }
                Check(GameManager.Instance.Detections == det0 && maxAware < 0.5f, $"Nível {i + 1}: início seguro (ninguém vê o jogador parado no ponto de partida; consciência máx. {maxAware:0.00})");
                if (i == 2) yield return HackAndDoorTests();
                if (i == 3) yield return CameraAndBlackoutTests();
                yield return SolveLevel(i);
                if (i == 3) Check(M.Blackout && Interactable.All.OfType<SecurityCamera>().All(c => c.Disabled) && GuardSquad.VisionMultiplier < 1f, "Blackout: câmaras desligadas e visão dos guardas reduzida");
                if (i == 4) Check(GuardSquad.RadioJammed, "Antena sabotada: comunicações cortadas");
            }

            // --------------------------------------------------------- Indicador de movimento (nível 1)
            yield return Level(0);
            foreach (var e in EnemyAI.All.ToList()) e.gameObject.SetActive(false);
            Time.timeScale = 1f;
            P.SetDestination(P.transform.position + Vector3.forward * 6f, true);
            Check(P.LastPath.Result == PlayerController.PathResult.Valid, "Indicador: destino livre → VÁLIDO");
            yield return Wait(0.15f);
            yield return Shot("indicador_valido");
            var crate = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).First(c => c.name == "Crate" && c.bounds.size.y > 1.4f);
            P.SetDestination(crate.bounds.center, true);
            Check(P.LastPath.Result == PlayerController.PathResult.Partial, "Indicador: clique dentro de uma caixa → percurso INTERROMPIDO");
            P.ClearPath();
            P.SetDestination(new Vector3(500f, 0f, 500f), true);
            Check(P.LastPath.Result == PlayerController.PathResult.Unreachable && !P.HasMoveInput, "Indicador: destino fora do mapa → INACESSÍVEL");

            DifficultyReport();
            Check(_errors == 0, $"Campanha: sem erros/exceções ({_errors})");
            foreach (var e in _errorLines) Log("    " + e);
        }

        /// <summary>Tabela da curva de dificuldade (dados de cada nível) e verificação de que sobe.</summary>
        private void DifficultyReport()
        {
            Log("\n=== CURVA DE DIFICULDADE ===");
            Log("  OP  FASE           MAPA   GUARDAS  CÂMARAS PORTAS OBJ(obr/opc) VISÃO  REAÇÃO RÁDIO CADÁV.  ÍNDICE");
            float prevPhase = -1f;
            bool rising = true;
            var levels = LevelData.All;
            var scores = new List<float>();
            for (int i = 0; i < levels.Length; i++)
            {
                var l = levels[i];
                int req = l.Mission.objectives.Count(o => !o.optional), opt = l.Mission.objectives.Count(o => o.optional);
                int doors = l.Count(c => c == 'D');
                float area = l.Cols * l.RowsCount * 4f;
                float score = l.GuardCount * 1f + l.CameraCount * 0.8f + doors * 0.5f + req * 0.7f + (l.CorpseInvestigation ? 1.5f : 0f)
                              + l.RadioRange * 2f + l.GuardViewDistance * 0.3f + l.GuardReaction * 2f + area / 400f;
                scores.Add(score);
                Log($"  {i + 1:00}  {LevelData.TierName(i),-14} {l.Cols}x{l.RowsCount,-3} {l.GuardCount,5}  {l.CameraCount,6} {doors,6}   {req,3}/{opt,-3}     {l.GuardViewDistance,4:0.0}  {l.GuardReaction,5:0.00} {l.RadioRange,5:0.00}  {(l.CorpseInvestigation ? "sim" : "não"),-5} {score,6:0.0}");
            }
            for (int phase = 0; phase < 5; phase++)
            {
                float avg = (scores[phase * 2] + scores[phase * 2 + 1]) / 2f;
                if (avg <= prevPhase) rising = false;
                prevPhase = avg;
            }
            Check(rising, "A dificuldade média sobe em todas as 5 fases (introdução → especialista)");
        }
    }
}
#endif
