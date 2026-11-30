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
    /// Validação da personagem animada e dos diamantes:
    ///  - modelo 3D/Animator integrados (clipes, camadas, faca na mão);
    ///  - deslize dos pés: velocidade horizontal dos pés no MUNDO enquanto estão apoiados (deve ser ~0);
    ///  - paragem: a animação de locomoção pára quando o jogador pára; viragens suaves sem desvio residual;
    ///  - estados do Animator visitados durante toda a validação (locomoção, furtivo, ações, reação, morte…);
    ///  - diamantes em todos os níveis: malha/material/shader, sem colisores, recolha + animação de recolha;
    ///  - desempenho: tempo médio de frame com a personagem e os diamantes.
    /// </summary>
    public partial class VeilQA
    {
        private static readonly HashSet<string> VisitedStates = new HashSet<string>();
        private static readonly string[] ExpectedStates =
        {
            "Locomotion", "Sneak", "StartMove", "StopMove", "IdleLook", "IdleShift", "StabFront", "StabBack",
            "InteractTerminal", "InteractSearch", "InteractSabotage", "InteractDoor", "Hit", "Death"
        };

        /// <summary>Corre em paralelo com todos os testes: regista os estados do Animator do jogador.</summary>
        private IEnumerator RecordAnimatorStates()
        {
            while (true)
            {
                var anim = GameManager.Instance != null && GameManager.Instance.Player != null
                    ? GameManager.Instance.Player.GetComponent<PlayerAnimator>() : null;
                if (anim != null && anim.Active)
                {
                    var info = anim.Animator.GetCurrentAnimatorStateInfo(0);
                    foreach (var s in ExpectedStates) if (info.IsName(s)) VisitedStates.Add(s);
                }
                yield return null;
            }
        }

        private static Transform Bone(Animator a, HumanBodyBones b) => a.isHuman ? a.GetBoneTransform(b) : null;

        // ================================================================== Personagem
        private IEnumerator AnimAudit()
        {
            Log("\n=== Personagem 3D e animações ===");
            yield return LoadAndPlay(0);
            var player = P;
            var pa = player.GetComponent<PlayerAnimator>();
            bool active = pa != null && pa.Active;
            Check(active, "Modelo 3D animado carregado (Resources/VEIL_PlayerCharacter) e Animator ativo");
            if (!active) yield break;
            var anim = pa.Animator;
            Check(anim.isHuman && anim.avatar != null && anim.avatar.isValid, "Avatar Humanoid válido");
            var clips = anim.runtimeAnimatorController.animationClips.Select(c => c.name).Distinct().ToList();
            string[] expected = { "Idle", "Walk", "Run", "CrouchIdle", "CrouchWalk", "SneakRun", "StartWalk", "StopWalk", "TurnLeft", "TurnRight",
                "AlertIdle", "IdleLook", "IdleShift", "LeanLeft", "LeanRight", "LeanNeutral", "StabFront", "StabBack", "Typing", "Search",
                "Sabotage", "UseDoor", "HitReaction", "Death" };
            var missing = expected.Where(e => !clips.Contains(e)).ToList();
            Check(missing.Count == 0, $"Animator Controller com as {expected.Length} animações ({clips.Count} clipes){(missing.Count > 0 ? " — em falta: " + string.Join(", ", missing) : "")}");
            Check(anim.layerCount >= 2 && anim.GetLayerWeight(1) > 0.99f, $"Camada aditiva de inclinação ativa ({anim.layerCount} camadas: {string.Join(", ", Enumerable.Range(0, anim.layerCount).Select(anim.GetLayerName))})");
            var hand = Bone(anim, HumanBodyBones.RightHand);
            var knife = hand != null ? hand.Find("Knife") : null;
            Check(knife != null, "Faca presa ao osso da mão direita (segue a animação)");
            var rig = player.GetComponentInChildren<CharacterRigInfo>();
            Log($"    velocidades nativas: andar {rig.walkSpeed} · correr {rig.runSpeed} · agachado {rig.crouchSpeed} · furtivo {rig.sneakRunSpeed} m/s (jogador: {player.moveSpeed} m/s)");
            var smr = player.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null)
            {
                Log($"    malha: {smr.sharedMesh.vertexCount} vértices, {smr.sharedMesh.triangles.Length / 3} triângulos, {smr.sharedMaterials.Length} materiais, {smr.bones.Length} ossos");
                Check(smr.sharedMaterials.All(m => m != null && m.shader != null && m.shader.isSupported && !m.shader.name.Contains("Error")), "Materiais da personagem válidos (URP, sem shaders em falta)");
                // Altura real (vértices) = altura dos guardas; as bounds do SkinnedMeshRenderer têm margem e não servem
                var (lo, hi) = BakedHeight(smr);
                Check(Mathf.Abs((hi - lo) - CharacterFactory.CharacterHeight) < 0.08f,
                    $"Altura da personagem = altura dos guardas ≈ {CharacterFactory.CharacterHeight} m ({hi - lo:F2} m; bounds com margem {smr.bounds.size.y:F2} m)");
            }

            var guards = SetGuardsActive(false);
            Time.timeScale = 1f;

            // ---- Deslize dos pés a correr (postura normal e furtiva)
            PlayerAnimator.QAForceCrouch = 0;
            yield return FootSlideRun(player, anim, "corrida");
            PlayerAnimator.QAForceCrouch = 1;
            yield return Wait(0.6f);
            yield return FootSlideRun(player, anim, "corrida furtiva");
            PlayerAnimator.QAForceCrouch = 0;
            yield return Wait(0.5f);

            // ---- Parar: a animação deixa de "andar" e o corpo alinha com a direção real
            yield return StopCheck(player, anim, pa);

            yield return Closeup("personagem_parado", player.transform.position + Vector3.up * 0.95f, 3.4f, 25f);
            yield return Closeup("personagem_vista_jogo", player.transform.position + Vector3.up * 0.9f, 7f, 57f);
            // ---- Variações de Idle (parado sem perigo por perto)
            PlayerAnimator.QAForceCrouch = 0;
            float waited = 0f;
            while (waited < 14f && !(VisitedStates.Contains("IdleLook") || VisitedStates.Contains("IdleShift"))) { waited += Time.deltaTime; yield return null; }
            Check(VisitedStates.Contains("IdleLook") || VisitedStates.Contains("IdleShift"), $"Variação de Idle tocou sozinha ao fim de {waited:F1} s parado");

            // ---- Viragem no sítio: o corpo visível acompanha suavemente (sem saltos)
            yield return TurnCheck(player, pa);

            // ---- Transições do Animator: cada ação é alcançada pelos seus parâmetros (a partir da locomoção)
            yield return TransitionTests(anim);

            // ---- Reação a um tiro e morte
            PlayerAnimator.QAForceCrouch = -1;
            player.Health.SetInvulnerable(0f);
            yield return null;
            player.Health.TakeDamage(10f, player.transform.position + player.transform.forward * 5f);
            yield return Wait(0.25f);
            Check(VisitedStates.Contains("Hit"), "Reação a tiro (estado Hit) tocou");
            yield return Wait(0.6f);
            player.Health.TakeDamage(9999f, player.transform.position + player.transform.forward * 5f);
            yield return Wait(2.2f);
            var head = Bone(anim, HumanBodyBones.Head);
            Check(VisitedStates.Contains("Death"), "Animação de morte tocou");
            if (head != null) Check(head.position.y < 0.7f, $"Depois da morte o corpo fica no chão (cabeça a {head.position.y:F2} m)");
            SetGuardsActive(true, guards);
        }

        /// <summary>
        /// Corre em linha reta e mede a velocidade horizontal (no mundo) dos dedos dos pés enquanto estão apoiados.
        /// Pés presos ao chão → ~0 m/s; pés a "patinar" → perto da velocidade do jogador.
        /// </summary>
        private IEnumerator FootSlideRun(PlayerController player, Animator anim, string label)
        {
            // trajeto reto e comprido, sem obstáculos
            Vector3 a = Vector3.zero, b = Vector3.zero; bool found = false;
            for (int i = 0; i < 400 && !found; i++)
            {
                a = RandomNavPoint(); b = RandomNavPoint();
                if (Vector3.Distance(a, b) < 13f) continue;
                found = !NavMesh.Raycast(a, b, out _, NavMesh.AllAreas);
            }
            if (!found) { Log($"    (sem trajeto reto de 13 m para medir a {label})"); yield break; }
            Teleport(player, a);
            player.transform.rotation = Quaternion.LookRotation(Flatten(b - a));
            yield return Wait(0.6f);
            player.SetDestination(b);

            var feet = new[] { Bone(anim, HumanBodyBones.LeftToes) ?? Bone(anim, HumanBodyBones.LeftFoot), Bone(anim, HumanBodyBones.RightToes) ?? Bone(anim, HumanBodyBones.RightFoot) };
            var samples = new List<(float y, float speed, float body)>();
            var csv = new System.Text.StringBuilder("t;pe;y;v;corpo\n");
            var last = feet.Select(f => f.position).ToArray();
            Vector3 lastBody = player.transform.position;
            float t = 0f;
            while (player.HasMoveInput && t < 6f)
            {
                yield return null;
                float dt = Time.deltaTime; t += dt;
                float body = Flat(player.transform.position - lastBody) / dt;
                lastBody = player.transform.position;
                for (int k = 0; k < 2; k++)
                {
                    Vector3 p = feet[k].position;
                    float v = Flat(p - last[k]) / dt;
                    last[k] = p;
                    if (t > 0.45f && body > player.moveSpeed * 0.9f) { samples.Add((p.y, v, body)); csv.Append($"{t:F4};{k};{p.y:F4};{v:F3};{body:F3}\n"); }   // ritmo constante
                }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(_outDir, $"pes_{label.Replace(' ', '_')}.csv"), csv.ToString());
            if (label == "corrida") yield return Closeup("personagem_corrida", player.transform.position + Vector3.up * 0.9f, 3.2f, 20f, side: true);
            if (label == "corrida furtiva") yield return Closeup("personagem_furtivo", player.transform.position + Vector3.up * 0.7f, 3.2f, 20f, side: true);
            if (samples.Count < 20) { Check(false, $"Deslize dos pés ({label}): poucas amostras ({samples.Count})"); yield break; }
            float ground = samples.Min(s => s.y);
            var contact = samples.Where(s => s.y < ground + 0.035f).ToList();
            float slide = contact.Count > 0 ? contact.Average(s => s.speed) : 99f;
            float bodySpeed = samples.Average(s => s.body);
            float pct = slide / Mathf.Max(0.1f, bodySpeed) * 100f;
            Check(pct < 15f, $"Deslize dos pés ({label}): pés apoiados a {slide:F2} m/s com o corpo a {bodySpeed:F1} m/s ({pct:F0}% — sem sincronização seria ~100%) · {contact.Count}/{samples.Count} amostras com o pé no chão · {player.GetComponent<PlayerAnimator>().FootLocks} apoios presos por IK");
        }

        private IEnumerator StopCheck(PlayerController player, Animator anim, PlayerAnimator pa)
        {
            Vector3 a = player.transform.position;
            Vector3 b = a;
            for (int i = 0; i < 200; i++)
            {
                b = RandomNavPoint();
                if (Vector3.Distance(a, b) > 6f && !NavMesh.Raycast(a, b, out _, NavMesh.AllAreas)) break;
            }
            player.SetDestination(b);
            float t = 0f;
            while (player.HasMoveInput && t < 5f) { t += Time.deltaTime; yield return null; }
            yield return Wait(0.25f);
            float speedParam = anim.GetFloat(PlayerAnimator.SpeedHash);
            Check(speedParam < 0.15f, $"Ao parar, o Animator deixa de correr em 0,25 s (Speed = {speedParam:F2})");
            Check(VisitedStates.Contains("StartMove") && VisitedStates.Contains("StopMove"), "Animações de arrancar e parar tocaram");
            yield return Wait(0.6f);
            var feet = new[] { Bone(anim, HumanBodyBones.LeftFoot), Bone(anim, HumanBodyBones.RightFoot) };
            var p0 = feet.Select(f => f.position).ToArray();
            yield return Wait(0.3f);
            float drift = Mathf.Max(Flat(feet[0].position - p0[0]), Flat(feet[1].position - p0[1]));
            Check(drift < 0.06f, $"Parado: os pés ficam quietos (deslocamento {drift * 100f:F1} cm em 0,3 s)");
            float lag = Mathf.Abs(Mathf.DeltaAngle(player.model.eulerAngles.y, player.transform.eulerAngles.y));
            Check(lag < 1.5f, $"Corpo visível alinhado com a direção real ao parar (desvio {lag:F1}°)");
        }

        /// <summary>Regista a rotação final (a que é desenhada) de um Transform, depois de todos os LateUpdate.</summary>
        [DefaultExecutionOrder(10000)]
        private class RenderedYawProbe : MonoBehaviour
        {
            public Transform target;
            public float yaw, dt;
            public int frame;
            private void LateUpdate()
            {
                if (target == null) return;
                yaw = target.eulerAngles.y;
                dt = Time.deltaTime;
                frame = Time.frameCount;
            }
        }

        private IEnumerator TurnCheck(PlayerController player, PlayerAnimator pa)
        {
            Vector3 pos = player.transform.position;
            Vector3 behind = pos - player.transform.forward * 4f;
            if (!NavMesh.SamplePosition(behind, out var hit, 2f, NavMesh.AllAreas)) yield break;
            // Mede o corpo como é DESENHADO: depois do LateUpdate (onde o PlayerAnimator suaviza a viragem).
            // Ler a meio do frame (numa corrotina) mistura a raiz já rodada com o corpo ainda do frame anterior
            // e inventa "picos" que nunca aparecem no ecrã — sobretudo num frame mais longo.
            var probe = player.gameObject.AddComponent<RenderedYawProbe>();
            probe.target = player.model;
            yield return null;
            yield return null;
            float maxStep = 0f, lastYaw = probe.yaw;
            int lastFrame = probe.frame;
            string spike = "";
            player.SetDestination(hit.position);
            for (int i = 0; i < 25; i++)
            {
                yield return null;
                if (probe.frame == lastFrame) continue;
                lastFrame = probe.frame;
                float step = Mathf.Abs(Mathf.DeltaAngle(lastYaw, probe.yaw)) / Mathf.Max(0.001f, probe.dt);
                if (step > maxStep)
                {
                    maxStep = step;
                    spike = $"frame {i}: corpo {Mathf.DeltaAngle(lastYaw, probe.yaw):0.0}° em {probe.dt * 1000f:0.0} ms";
                }
                lastYaw = probe.yaw;
            }
            Destroy(probe);
            Log($"    diag viragem: {spike}");
            Check(maxStep < 1700f, $"Mudança de direção de 180° suave no corpo visível (pico {maxStep:F0}°/s; o jogador roda a {player.rotationSpeed:F0}°/s)");
            float t = 0f;
            while (player.HasMoveInput && t < 4f) { t += Time.deltaTime; yield return null; }
        }

        /// <summary>Liga cada parâmetro de ação e confirma que o estado certo do Animator toca (e que volta à locomoção).</summary>
        private IEnumerator TransitionTests(Animator anim)
        {
            int Attack = Animator.StringToHash("Attack"), AttackBack = Animator.StringToHash("AttackBack"),
                Interacting = Animator.StringToHash("Interacting"), InteractType = Animator.StringToHash("InteractType");
            IEnumerator Expect(string state, float timeout)
            {
                float t = 0f; bool seen = false;
                while (t < timeout && !seen) { seen = anim.GetCurrentAnimatorStateInfo(0).IsName(state); t += Time.deltaTime; yield return null; }
                if (seen) VisitedStates.Add(state);
                Check(seen, $"Transição para {state}{(seen ? $" em {t:F2} s" : " — não aconteceu")}");
            }
            IEnumerator BackToLoco()
            {
                float t = 0f;
                while (t < 2f && !anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion")) { t += Time.deltaTime; yield return null; }
                yield return Wait(0.2f);
            }
            foreach (bool back in new[] { false, true })
            {
                anim.SetBool(AttackBack, back);
                anim.SetTrigger(Attack);
                yield return Expect(back ? "StabBack" : "StabFront", 0.5f);
                yield return BackToLoco();
            }
            string[] interact = { "InteractTerminal", "InteractSearch", "InteractSabotage", "InteractDoor" };
            for (int i = 0; i < interact.Length; i++)
            {
                anim.SetInteger(InteractType, i);
                anim.SetBool(Interacting, true);
                yield return Expect(interact[i], 0.6f);
                anim.SetBool(Interacting, false);
                yield return BackToLoco();
            }
        }

        private IEnumerator AnimCoverage()
        {
            Log("\n=== Estados do Animator usados durante a validação ===");
            var missing = ExpectedStates.Where(s => !VisitedStates.Contains(s)).ToList();
            Log($"    visitados: {string.Join(", ", ExpectedStates.Where(VisitedStates.Contains))}");
            Check(missing.Count == 0, missing.Count == 0 ? "Todos os estados do Animator foram alcançados" : $"Estados nunca alcançados: {string.Join(", ", missing)}");
            yield break;
        }

        // ================================================================== Diamantes
        private IEnumerator GemAudit()
        {
            Log("\n=== Diamantes ===");
            int totalGems = 0;
            for (int level = 0; level < LevelManager.Count; level++)
            {
                yield return LoadAndPlay(level);
                var gems = Object.FindObjectsByType<Crystal>(FindObjectsSortMode.None);
                totalGems += gems.Length;
                int bad = 0, colliders = 0;
                foreach (var g in gems)
                {
                    var vis = g.GetComponent<GemVisual>();
                    var mr = g.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Diamond");
                    var mf = mr != null ? mr.GetComponent<MeshFilter>() : null;
                    bool ok = vis != null && mr != null && mf != null && mf.sharedMesh != null && mr.sharedMaterial != null
                              && mr.sharedMaterial.shader.name == "VEIL/Gem" && mr.sharedMaterial.shader.isSupported
                              && Mathf.Abs(mf.sharedMesh.bounds.size.x * mr.transform.lossyScale.x - GemVisual.Diameter) < 0.03f;
                    if (!ok) bad++;
                    colliders += g.GetComponentsInChildren<Collider>(true).Length;
                }
                Check(bad == 0 && colliders == 0, $"Nível {level + 1}: {gems.Length} diamantes lapidados (shader VEIL/Gem, ~{GemVisual.Diameter} m, sem colisores){(bad > 0 ? $" — {bad} com problemas" : "")}{(colliders > 0 ? $" — {colliders} colisores" : "")}");
                if (level == 0 && gems.Length > 0) yield return GemPickupCheck(gems[0]);
                if (level == 0) yield return Shot("diamantes");
                if (level == 1 && gems.Length > 0) { yield return Wait(0.5f); yield return Closeup("diamante_perto", gems[0].transform.position, 1.6f, 38f); yield return Closeup("diamante_jogo", gems[0].transform.position, 4.5f, 57f); }
            }
            var mesh = GemVisual.DiamondMesh();
            Log($"    malha do diamante: {mesh.triangles.Length / 3} triângulos ({mesh.vertexCount} vértices, facetas com normais próprias) · {totalGems} diamantes no total");
            Check(mesh.triangles.Length / 3 >= 100, "Lapidação brilhante completa (57 facetas + rondízio)");
        }

        private IEnumerator GemPickupCheck(Crystal gem)
        {
            var gm = GameManager.Instance;
            var player = P;
            var guards = SetGuardsActive(false);
            int before = gm.GemsCollected;
            Vector3 gp = gem.transform.position;
            // aproximação (antecipação) e recolha
            if (NavMesh.SamplePosition(new Vector3(gp.x, 0f, gp.z), out var hit, 2f, NavMesh.AllAreas))
            {
                Vector3 dir = Flatten(gp - player.transform.position);
                Vector3 start = hit.position - (dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward) * 3f;
                if (NavMesh.SamplePosition(start, out var s, 2f, NavMesh.AllAreas)) Teleport(player, s.position);
                yield return Wait(0.3f);
                var diamond = gem.transform.Find("Diamond");
                float y0 = diamond != null ? diamond.localPosition.y : 0f;
                player.SetDestination(hit.position);
                float t = 0f; float maxLift = 0f;
                while (gem != null && t < 6f)
                {
                    if (diamond != null) maxLift = Mathf.Max(maxLift, diamond.localPosition.y);
                    t += Time.deltaTime; yield return null;
                }
                Check(gem == null && gm.GemsCollected == before + 1, $"Recolha do diamante funciona (contagem {before} → {gm.GemsCollected})");
                Check(maxLift > y0 + 0.05f || maxLift > 0.1f, $"Antecipação: o diamante sobe quando o jogador se aproxima ({maxLift:F2} m)");
                var fx = Object.FindFirstObjectByType<GemCollectFx>();
                Check(fx != null, "Animação de recolha iniciada (voa para o jogador)");
                yield return Wait(1.3f);
                Check(Object.FindFirstObjectByType<GemCollectFx>() == null, "Efeito de recolha termina e limpa-se sozinho (< 1,3 s)");
            }
            SetGuardsActive(true, guards);
        }

        // ================================================================== Desempenho
        private IEnumerator PerfAudit()
        {
            Log("\n=== Desempenho ===");
            int heavy = 0;
            int Gems(int i) => LevelData.All[i].Map.Sum(row => row.Count(ch => ch == 'G'));
            for (int i = 0; i < LevelManager.Count; i++) if (Gems(i) > Gems(heavy)) heavy = i;
            yield return LoadAndPlay(heavy);
            var player = P;
            player.Health.SetInvulnerable(1e6f);
            yield return Wait(1f);
            int frames = 0; float time = 0f, worst = 0f;
            var sw = new System.Diagnostics.Stopwatch();
            while (time < 5f)
            {
                if (!player.HasMoveInput) player.SetDestination(RandomNavPoint());
                sw.Restart();
                yield return null;
                float dt = Time.unscaledDeltaTime;
                time += dt; frames++;
                worst = Mathf.Max(worst, dt);
            }
            float avg = time / frames * 1000f;
            int gems = Object.FindObjectsByType<Crystal>(FindObjectsSortMode.None).Length;
            Log($"    nível {heavy + 1} ({gems} diamantes, {EnemyAI.All.Count} guardas): {frames / time:F0} fps, frame médio {avg:F2} ms, pior {worst * 1000f:F1} ms ({(Application.isBatchMode ? "sem ecrã: CPU" : "com render")})");
            Check(avg < 16.7f, $"Frame médio abaixo de 16,7 ms (60 fps) com a personagem animada e os diamantes ({avg:F2} ms)");
            player.Health.SetInvulnerable(0f);
        }

        private static Vector3 Flatten(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Captura de perto (move a câmara principal só para esta imagem e repõe-a).</summary>
        private IEnumerator Closeup(string name, Vector3 target, float distance, float pitch, bool side = false)
        {
            var cam = Camera.main;
            if (cam == null) yield break;
            yield return null;
            var pos = cam.transform.position; var rot = cam.transform.rotation; float fov = cam.fieldOfView;
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            Vector3 fwd = player != null ? Flatten(player.model != null ? player.model.forward : player.transform.forward).normalized : Vector3.forward;
            Vector3 dir = side ? Quaternion.Euler(0f, 70f, 0f) * fwd : -Vector3.forward;
            dir = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, dir).normalized) * dir;
            cam.transform.position = target - dir.normalized * -distance;
            cam.transform.LookAt(target);
            cam.fieldOfView = 40f;
            string file = System.IO.Path.Combine(_outDir, $"{++_shot:00}_{name}.png");
            RenderCameraTo(file);
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
            Log($"    captura: {System.IO.Path.GetFileName(file)}");
        }
    }
}
#endif
