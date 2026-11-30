#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AulaFSM.Enemy;
using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;
using UnityEngine.AI;

namespace AulaFSM.QA
{
    /// <summary>
    /// Validação (argumento -qaguards):
    ///  1. escala do assassino = altura dos guardas, pés no chão, modelo dentro da cápsula;
    ///  2. disparos: caixas (altas e baixas) e caixas encostadas ao guarda bloqueiam o dano; em campo aberto acerta;
    ///  3. animações dos guardas: Animator + Blend Tree, Speed sincronizado com o NavMeshAgent, Idle com movimento,
    ///     Walk/Run com passada proporcional à velocidade (pé de apoio parado no chão), Turn ao rodar no sítio.
    /// </summary>
    public partial class VeilQA
    {
        private IEnumerator GuardAudit()
        {
            // Os testes seguintes escolhem posições com Random: este teste não pode alterar a sequência deles
            var randomState = Random.state;
            yield return GuardAuditBody();
            Random.state = randomState;
        }

        private IEnumerator GuardAuditBody()
        {
            yield return LoadAndPlay(0);
            var gm = GameManager.Instance;
            var player = gm.Player;
            Log("\n=== Assassino, disparos e animações dos guardas (nível 1) ===");

            ModelScaleChecks(player);

            var guards = EnemyAI.All.ToList();
            var guard = guards[0];
            foreach (var g in guards.Skip(1)) g.gameObject.SetActive(false);
            guard.enabled = false;       // a FSM do guarda fica parada: o teste controla-o
            player.enabled = false;      // o jogador também (o estado "Ferido" empurrava-o)
            yield return null;

            yield return ShotChecks(guard, player);
            yield return GuardAnimationChecks(guard);

            player.enabled = true;
            guard.enabled = true;
            foreach (var g in guards.Skip(1)) if (g != null) g.gameObject.SetActive(true);
        }

        /// <summary>
        /// Altura real de uma malha animada (vértices deformados na pose atual), em coordenadas do mundo.
        /// O BakeMesh de uma malha com esqueleto já inclui a escala dos ossos/raiz: por isso só se aplica a posição
        /// e a rotação do renderer (aplicar também a escala contaria a escala duas vezes).
        /// </summary>
        private static (float lo, float hi) BakedHeight(SkinnedMeshRenderer smr)
        {
            var mesh = new Mesh();
            smr.BakeMesh(mesh, false);
            float lo = float.MaxValue, hi = float.MinValue;
            var t = smr.transform;
            foreach (var v in mesh.vertices)
            {
                float y = (t.position + t.rotation * v).y;
                lo = Mathf.Min(lo, y);
                hi = Mathf.Max(hi, y);
            }
            Object.Destroy(mesh);
            return (lo, hi);
        }

        /// <summary>Altura do chão real debaixo de um ponto (colisor "Floor").</summary>
        private static float FloorY(Vector3 at)
        {
            foreach (var h in Physics.RaycastAll(at + Vector3.up * 3f, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.name == "Floor") return h.point.y;
            return 0f;
        }

        // ------------------------------------------------------------------ 1. Escala
        private void ModelScaleChecks(PlayerController player)
        {
            var smr = player.model != null ? player.model.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            if (smr == null) { Log("  (sem modelo 3D do assassino — personagem procedimental)"); return; }

            var (minY, maxY) = BakedHeight(smr);
            float height = maxY - minY;
            float floor = FloorY(player.transform.position);

            // Altura de um guarda normal (sem contornos nem arma), medida a partir dos pés (raiz do guarda)
            float guardHeight = 0f, guardFeet = 0f;
            var normal = EnemyAI.All.FirstOrDefault(e => e.type == GuardType.Normal);
            if (normal != null)
            {
                var weapon = normal.transform.Find("Model/Body/WeaponPivot");
                float top = 0f;
                foreach (var r in normal.transform.Find("Model").GetComponentsInChildren<Renderer>())
                    if (r.name != "Outline" && (weapon == null || !r.transform.IsChildOf(weapon)))
                        top = Mathf.Max(top, r.bounds.max.y);
                guardHeight = top - normal.transform.position.y;
                guardFeet = normal.transform.position.y - FloorY(normal.transform.position);
            }

            Check(Mathf.Abs(height - CharacterFactory.CharacterHeight) / CharacterFactory.CharacterHeight < 0.03f,
                $"Assassino com {height:F2} m em pé (referência dos guardas {CharacterFactory.CharacterHeight} m; guarda normal mede {guardHeight:F2} m)");
            Check(Mathf.Abs(height - guardHeight) < 0.08f, "Assassino e guarda normal com a mesma altura (±8 cm)");
            Check(Mathf.Abs(minY - floor) < 0.04f, $"Pés do assassino no chão (vértice mais baixo a {(minY - floor) * 100f:F1} cm do chão)");
            Log($"    pés do guarda a {guardFeet * 100f:F1} cm do chão (raiz do NavMeshAgent)");
            var cc = player.Controller;
            float capTop = player.transform.position.y + cc.center.y + cc.height * 0.5f;
            Check(maxY <= capTop + 0.02f, $"Modelo dentro da cápsula do CharacterController (topo {maxY:F2} m ≤ {capTop:F2} m)");
            Check(Mathf.Abs(player.model.lossyScale.x - player.model.lossyScale.y) < 1e-3f && Mathf.Abs(player.model.lossyScale.y - player.model.lossyScale.z) < 1e-3f,
                $"Escala uniforme do modelo ({player.model.lossyScale.x:F3}) — esqueleto e animações com as mesmas proporções");
        }

        // ------------------------------------------------------------------ 2. Disparos
        private IEnumerator ShotChecks(EnemyAI guard, PlayerController player)
        {
            // Vida alta para medir o dano sem o jogador morrer (a morte acabaria o nível a meio dos testes)
            float oldMax = player.Health.maxHealth;
            player.Health.maxHealth = 100000f;
            player.Health.Heal(100000f);
            player.Health.SetInvulnerable(0f);

            IEnumerator Fire(Vector3 guardPos, Vector3 playerPos, int shots, System.Action<float> result)
            {
                float lost = 0f;
                for (int i = 0; i < shots; i++)
                {
                    guard.Agent.Warp(guardPos);
                    Teleport(player, playerPos);
                    Vector3 look = playerPos - guardPos; look.y = 0f;
                    guard.transform.rotation = Quaternion.LookRotation(look);
                    player.Health.Heal(1000f);
                    float before = player.Health.Current;
                    guard.Shoot();
                    for (float t = 0f; t < 0.35f; t += Time.deltaTime)
                    {
                        Teleport(player, playerPos);
                        yield return null;
                    }
                    lost += before - player.Health.Current;
                }
                player.Health.Heal(1000f);
                result(lost);
            }

            // Ponto aberto para o controlo
            Vector3 open = Vector3.zero;
            for (int i = 0; i < 400; i++)
            {
                Vector3 p = RandomNavPoint();
                bool blocked = Physics.OverlapSphere(p + Vector3.up, 4f, ~0, QueryTriggerInteraction.Ignore).Any(IsObstacle);
                if (!blocked) { open = p; break; }
            }

            float control = 0f;
            yield return Fire(open, open + Vector3.forward * 3f, 4, v => control = v);
            Check(control > 0f, $"Controlo: em campo aberto a 3 m os tiros acertam (perdeu {control:0} de vida)");

            foreach (bool low in new[] { false, true })
            {
                // Caixa com chão livre dos dois lados (procura nos níveis carregados, eixo X ou Z)
                BoxCollider crate = null;
                Vector3 axis = Vector3.right;
                foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
                {
                    if (c.name != "Crate" || !(low ? c.bounds.size.y < 1f : c.bounds.size.y > 1.4f)) continue;
                    Vector3 cc0 = c.bounds.center; cc0.y = 0f;
                    foreach (var ax in new[] { Vector3.right, Vector3.forward })
                    {
                        float h0 = Vector3.Scale(c.bounds.extents, ax).magnitude;
                        if (NavMesh.SamplePosition(cc0 + ax * (h0 + 1.2f), out var a, 0.25f, NavMesh.AllAreas) &&
                            NavMesh.SamplePosition(cc0 - ax * (h0 + 1.2f), out var b, 0.25f, NavMesh.AllAreas)) { crate = c; axis = ax; break; }
                    }
                    if (crate != null) break;
                }
                string kind = low ? "BAIXA (0,75 m, abaixo da altura da bala)" : "ALTA";
                if (crate == null) { Log($"  (sem caixa {kind} com chão livre dos dois lados neste nível)"); continue; }
                Vector3 cp = crate.bounds.center; cp.y = 0f;
                float half = Vector3.Scale(crate.bounds.extents, axis).magnitude;

                float lost = 0f;
                yield return Fire(cp + axis * (half + 1.2f), cp - axis * (half + 1.2f), 4, v => lost = v);
                Check(lost <= 0f, $"Caixa {kind} entre o guarda e o jogador → nenhum dano (perdeu {lost:0})");

                // Guarda encostado à caixa: o cano ficaria do outro lado (antes a bala nascia já atrás da caixa)
                lost = 0f;
                yield return Fire(cp + axis * (half + 0.62f), cp - axis * (half + 1.0f), 4, v => lost = v);
                Check(lost <= 0f, $"Guarda ENCOSTADO à caixa {kind} → nenhum dano (perdeu {lost:0})");
                Check(!guard.HasLineOfFire(), $"  linha de fogo bloqueada pela caixa {kind} (o guarda não entra em Disparar)");
            }
            guard.Agent.Warp(open);
            Teleport(player, open + Vector3.forward * 12f);
            player.Health.maxHealth = oldMax;
            player.Health.Heal(oldMax);
            yield return null;
        }

        // ------------------------------------------------------------------ 3. Animações
        private IEnumerator GuardAnimationChecks(EnemyAI guard)
        {
            int brains = 0, healths = 0;
            foreach (var g in Object.FindObjectsByType<GuardAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                brains = Mathf.Max(brains, g.GetComponents<EnemyAI>().Length);
                healths = Mathf.Max(healths, g.GetComponents<Health>().Length);
            }
            Check(brains == 1 && healths == 1, $"Cada guarda tem exatamente um EnemyAI e um Health (máx. {brains} / {healths})");

            var ga = guard.GetComponent<GuardAnimator>();
            var anim = ga != null ? ga.Animator : null;
            Check(anim != null && anim.runtimeAnimatorController != null && anim.runtimeAnimatorController.name == GuardAnimator.ControllerResource,
                "Guarda com Animator e Animator Controller (VEIL_Guard)");
            if (anim == null) yield break;
            Check(!anim.applyRootMotion, "Apply Root Motion desligado (o NavMeshAgent controla a posição)");
            var parms = anim.parameters.Select(p => p.name).ToList();
            Check(parms.Contains("Speed") && parms.Contains("Turn"), "Parâmetros Speed e Turn no Animator");
            var clips = anim.runtimeAnimatorController.animationClips.Select(c => c.name).Distinct().ToList();
            Check(new[] { "Guard_Idle", "Guard_Walk", "Guard_Run", "Guard_TurnLeft", "Guard_TurnRight" }.All(clips.Contains),
                "Blend Tree com Idle, Walk, Run, TurnLeft e TurnRight");

            var model = guard.transform.Find("Model");
            Log($"    diag: Animator init={anim.isInitialized} enabled={anim.enabled} ativo={anim.isActiveAndEnabled} params={anim.parameterCount} " +
                $"culling={anim.cullingMode} GuardAnimator.enabled={ga.enabled} agente onNavMesh={guard.Agent.isOnNavMesh} enabled={guard.Agent.enabled}");
            var hipL = model.Find("HipL");
            var hipR = model.Find("HipR");
            var body = model.Find("Body");
            var neck = model.Find("Body/Neck");
            float L = CharacterFactory.LegLength;

            // ---- Idle: parado, mas com respiração e a olhar à volta
            guard.StopMoving();
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) yield return null;
            float yMin = float.MaxValue, yMax = float.MinValue, nMin = float.MaxValue, nMax = float.MinValue;
            for (float t = 0f; t < 2.5f; t += Time.deltaTime)
            {
                yMin = Mathf.Min(yMin, body.localPosition.y); yMax = Mathf.Max(yMax, body.localPosition.y);
                float ny = Mathf.DeltaAngle(0f, neck.localEulerAngles.y);
                nMin = Mathf.Min(nMin, ny); nMax = Mathf.Max(nMax, ny);
                yield return null;
            }
            Check(anim.GetFloat("Speed") < 0.1f && (yMax - yMin) > 0.003f && (nMax - nMin) > 5f,
                $"Idle: parado (Speed {anim.GetFloat("Speed"):0.00}) com respiração ({(yMax - yMin) * 1000f:0} mm) e a olhar à volta ({nMax - nMin:0}°)");

            // ---- Walk / Run: passada sincronizada com a velocidade real (pé de apoio parado no chão)
            foreach (var (label, speed) in new[] { ("Walk", guard.Speed(guard.patrolSpeed)), ("Run", guard.Speed(guard.chaseSpeed)) })
            {
                // Destino com um troço reto longo no início (para medir a passada em velocidade constante)
                Vector3 start = guard.transform.position;
                Vector3 far = start;
                float best = 0f;
                for (int i = 0; i < 150; i++)
                {
                    Vector3 p = RandomNavPoint();
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(start, p, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete || path.corners.Length < 2) continue;
                    float firstLeg = Vector3.Distance(path.corners[0], path.corners[1]);
                    if (firstLeg > best) { best = firstLeg; far = p; }
                }
                Log($"    {label}: troço reto de {best:0.0} m");
                guard.MoveTo(far, speed);
                for (float t = 0f; t < 0.6f; t += Time.deltaTime) yield return null; // acelerar

                var slides = new List<float>();
                float swingMax = 0f, speedErr = 0f;
                int samples = 0;
                Vector3 lastL = hipL.TransformPoint(0f, -L, 0f), lastR = hipR.TransformPoint(0f, -L, 0f);
                for (float t = 0f; t < 1.6f && !guard.ReachedDestination; t += Time.deltaTime)
                {
                    yield return null;
                    float dt = Time.deltaTime;
                    Vector3 fl = hipL.TransformPoint(0f, -L, 0f), fr = hipR.TransformPoint(0f, -L, 0f);
                    Vector3 vl = (fl - lastL) / dt, vr = (fr - lastR) / dt;
                    vl.y = 0f; vr.y = 0f;
                    lastL = fl; lastR = fr;
                    float bodySpeed = ga.MeasuredSpeed;
                    if (bodySpeed < 0.5f) continue;
                    // pé de apoio = o mais baixo; a velocidade dele no mundo deve ser ~0
                    float planted = fl.y < fr.y ? vl.magnitude : vr.magnitude;
                    slides.Add(planted / bodySpeed);
                    swingMax = Mathf.Max(swingMax, Mathf.Abs(Mathf.DeltaAngle(0f, hipL.localEulerAngles.x)));
                    float modelScale = model.localScale.x;
                    speedErr += Mathf.Abs(anim.GetFloat("Speed") * modelScale - Mathf.Min(bodySpeed, GuardAnimator.NativeRunSpeed * modelScale));
                    samples++;
                }
                guard.StopMoving();
                if (samples < 10) { Check(false, $"{label}: o guarda não andou o suficiente para medir"); continue; }
                slides.Sort();
                float median = slides[slides.Count / 2];
                Check(speedErr / samples < 0.35f, $"{label} a {speed:0.0} m/s: parâmetro Speed acompanha a velocidade real (erro médio {speedErr / samples:0.00} m/s)");
                Check(swingMax > (label == "Run" ? 22f : 10f), $"{label}: as pernas andam (amplitude {swingMax:0}°)");
                Check(median < 0.3f, $"{label}: pé de apoio quase parado no chão (deslize mediano {median * 100f:0}% da velocidade)");
                for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
            }

            // ---- Turn: rodar no sítio mostra os passos de viragem
            guard.StopMoving();
            for (float t = 0f; t < 0.4f; t += Time.deltaTime) yield return null;
            float maxTurn = 0f;
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                guard.transform.Rotate(0f, 150f * Time.deltaTime, 0f);
                maxTurn = Mathf.Max(maxTurn, Mathf.Abs(anim.GetFloat("Turn")));
                yield return null;
            }
            Check(maxTurn > 0.4f, $"Turn: ao rodar no sítio a Blend Tree usa a viragem (Turn até {maxTurn:0.00})");
            for (float t = 0f; t < 0.8f; t += Time.deltaTime) yield return null;
            Check(Mathf.Abs(anim.GetFloat("Turn")) < 0.15f, $"Turn volta a 0 suavemente quando pára de rodar ({anim.GetFloat("Turn"):0.00})");
        }
    }
}
#endif
