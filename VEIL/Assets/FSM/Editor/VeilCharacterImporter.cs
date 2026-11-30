using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AulaFSM.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AulaFSM.EditorTools
{
    /// <summary>
    /// Integração automática da personagem 3D (gerada pelo Blender a partir de Tools/Blender/veil_character.py,
    /// ou descarregada do Mixamo / outro modelo Humanoid).
    ///
    /// Basta pôr os FBX em Assets/VEIL/Character com estes nomes (ver LEIA-ME.txt nessa pasta):
    ///   Character.fbx (modelo com pele)  ·  Idle · Walk · Run  (obrigatórios)
    ///   CrouchIdle · CrouchWalk · SneakRun · TurnLeft · TurnRight · StartWalk · StopWalk · AlertIdle · IdleLook · IdleShift
    ///   LeanLeft · LeanRight · LeanNeutral · StabFront · StabBack · Typing · Search · Sabotage · UseDoor · HitReaction · Death  (opcionais)
    /// Com VEIL_rig.json (escrito pelo gerador do Blender) as velocidades nativas de cada ciclo vêm daí.
    ///
    /// O importador:
    ///  1. configura os FBX como Humanoid (as animações copiam o Avatar do Character.fbx), sem root motion
    ///     (o CharacterController manda na posição) e com loops nas animações cíclicas;
    ///  2. gera o Animator Controller:
    ///       camada Base — Blend Tree 2D de locomoção (Idle↔Alerta, rodar, andar, correr), Blend Tree furtiva,
    ///       arrancar/parar, variações de Idle, eliminações, interações, reação a tiro e morte (IK de cabeça);
    ///       camada "Inclinacao" (aditiva) — inclina o corpo para dentro das curvas;
    ///  3. cria o prefab Resources/VEIL_PlayerCharacter (materiais URP, faca presa à mão) que o jogo usa sozinho.
    /// Menu: VEIL > Personagem.
    /// </summary>
    public class VeilCharacterImporter : AssetPostprocessor
    {
        public const string Folder = "Assets/VEIL/Character";
        private const string ControllerPath = Folder + "/VEIL_Player.controller";
        private const string RigJsonPath = Folder + "/VEIL_rig.json";
        private const string PrefabPath = "Assets/FSM/Resources/" + DemoBootstrap.PlayerCharacterResource + ".prefab";
        private const string CharacterFile = "Character";
        private const string BlenderScript = "Tools/Blender/veil_character.py";

        private static readonly string[] Looping = { "Idle", "Walk", "Run", "CrouchIdle", "CrouchWalk", "SneakRun", "TurnLeft", "TurnRight",
            "Typing", "Search", "Sabotage", "UseDoor", "AlertIdle", "LeanLeft", "LeanRight", "LeanNeutral" };
        private static readonly string[] Additive = { "LeanLeft", "LeanRight", "LeanNeutral" };

        /// <summary>Mudar este número obriga o Unity a reimportar os FBX da personagem com as regras atuais.</summary>
        public override uint GetVersion() => 5; // 5: escala pela altura real (vértices) igual à dos guardas

        [InitializeOnLoadMethod]
        private static void CreateFolderOnLoad() => EditorApplication.delayCall += EnsureFolder;

        private static bool InFolder(string path) => path.Replace('\\', '/').StartsWith(Folder + "/");
        private static bool Generated => File.Exists(RigJsonPath);

        // ------------------------------------------------------------------ Importação dos FBX
        private void OnPreprocessModel()
        {
            if (!InFolder(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            // Mantém o nó "Armature" mesmo nos FBX só com esqueleto: a hierarquia tem de ser igual à do Avatar copiado
            importer.preserveHierarchy = true;

            if (name == CharacterFile)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = false;
                if (Generated)
                {
                    // Malha gerada: normais recalculadas (tecido suave, arestas vivas nas bolsas e fivelas)
                    importer.importNormals = ModelImporterNormals.Calculate;
                    importer.normalSmoothingAngle = 55f;
                    importer.importTangents = ModelImporterTangents.CalculateMikk;
                }
                return;
            }

            // Animações: reutilizam o esqueleto/Avatar do modelo principal
            var avatar = AssetDatabase.LoadAllAssetsAtPath($"{Folder}/{CharacterFile}.fbx").OfType<Avatar>().FirstOrDefault();
            if (avatar != null)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = avatar;
            }
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPreprocessAnimation()
        {
            if (!InFolder(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            if (name == CharacterFile) return;
            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = name;
                c.loopTime = Looping.Contains(name);
                // Sem deslocar a raiz: rotação, altura e posição XZ ficam na pose
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
                if (Additive.Contains(name) && c.lastFrame >= 2f)
                {
                    // Frame 0 = pose neutra de referência; o clipe (frames 1–2) só guarda a diferença
                    c.hasAdditiveReferencePose = true;
                    c.additiveReferencePoseFrame = c.firstFrame;
                    c.firstFrame += 1f;
                }
            }
            importer.clipAnimations = clips;
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!imported.Concat(moved).Any(p => InFolder(p) && (p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) || p.EndsWith(".json")))) return;
            EditorApplication.delayCall -= DelayedBuild;
            EditorApplication.delayCall += DelayedBuild;
        }

        private static void DelayedBuild() => Build(false);

        [MenuItem("VEIL/Personagem/Reconstruir a partir de Assets/VEIL/Character", priority = 10)]
        public static void BuildFromMenu() => Build(true);

        [MenuItem("VEIL/Personagem/Abrir pasta da personagem", priority = 11)]
        public static void OpenFolder()
        {
            EnsureFolder();
            EditorUtility.RevealInFinder(Folder + "/LEIA-ME.txt");
        }

        // ------------------------------------------------------------------ Gerar com o Blender (sem interface)
        [MenuItem("VEIL/Personagem/Gerar personagem e animações com o Blender (em segundo plano)", priority = 0)]
        public static void GenerateWithBlender()
        {
            string blender = FindBlender();
            if (blender == null)
            {
                Debug.LogError("[VEIL] Blender não encontrado. Instala o Blender (4.2+) ou define o caminho em EditorPrefs \"VEIL_BlenderPath\".");
                return;
            }
            string root = Path.GetDirectoryName(Application.dataPath);
            string script = Path.Combine(root, BlenderScript);
            if (!File.Exists(script)) { Debug.LogError($"[VEIL] Falta o script {BlenderScript}"); return; }
            var psi = new System.Diagnostics.ProcessStartInfo(blender,
                $"-b --factory-startup --python-exit-code 1 --python \"{script}\" -- \"{Path.Combine(root, Folder)}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            try
            {
                EditorUtility.DisplayProgressBar("VEIL", "Blender a gerar a personagem e as animações…", 0.4f);
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    var lines = output.Split('\n').Where(l => l.Contains("[VEIL]") || l.Contains("Error")).ToArray();
                    if (p.ExitCode != 0) Debug.LogError("[VEIL] O Blender falhou:\n" + output);
                    else Debug.Log("[VEIL] Personagem gerada pelo Blender:\n" + string.Join("\n", lines));
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.Refresh();
        }

        private static string FindBlender()
        {
            string pref = EditorPrefs.GetString("VEIL_BlenderPath", "");
            if (File.Exists(pref)) return pref;
            foreach (var baseDir in new[] { @"C:\Program Files\Blender Foundation", "/Applications" })
            {
                if (!Directory.Exists(baseDir)) continue;
                var exe = Directory.GetDirectories(baseDir).OrderByDescending(d => d)
                    .Select(d => File.Exists(Path.Combine(d, "blender.exe")) ? Path.Combine(d, "blender.exe") : Path.Combine(d, "Contents/MacOS/Blender"))
                    .FirstOrDefault(File.Exists);
                if (exe != null) return exe;
            }
            return null;
        }

        // ------------------------------------------------------------------ Construção
        /// <summary>Gera o Animator Controller e o prefab. Devolve true quando terminou (com ou sem personagem).</summary>
        public static bool Build(bool verbose)
        {
            EnsureFolder();
            string characterPath = $"{Folder}/{CharacterFile}.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(characterPath);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(characterPath).OfType<Avatar>().FirstOrDefault();
            if (model == null || avatar == null || !avatar.isHuman)
            {
                if (verbose) Debug.LogWarning($"[VEIL] Personagem: falta {characterPath} (modelo Humanoid com pele). Ver {Folder}/LEIA-ME.txt");
                return true;
            }

            // As animações importadas antes do modelo ficaram sem Avatar: reimportar (síncrono) com o Avatar certo
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path);
                if (name == CharacterFile) continue;
                var imp = (ModelImporter)AssetImporter.GetAtPath(path);
                if (imp.sourceAvatar != avatar) { imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; imp.sourceAvatar = avatar; imp.SaveAndReimport(); }
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                if (clip != null) clips[name] = clip;
            }

            var missing = new[] { "Idle", "Walk", "Run" }.Where(n => !clips.ContainsKey(n)).ToList();
            if (missing.Count > 0)
            {
                Debug.LogWarning($"[VEIL] Personagem: faltam as animações obrigatórias: {string.Join(", ", missing)}.fbx em {Folder}");
                return false;
            }

            // Escala a partir da altura REAL (vértices), não das bounds do SkinnedMeshRenderer (que têm margem)
            var fit = MeasureFit(model);
            var rigInfo = BuildController(clips, fit.scale, out string report);
            BuildPrefab(model, rigInfo, fit);
            AssetDatabase.SaveAssets();
            Debug.Log($"[VEIL] Personagem 3D pronta → {PrefabPath}\n{report}\n" +
                      $"Altura real {fit.rawHeight:F3} m × escala {fit.scale:F4} = {fit.rawHeight * fit.scale:F3} m (guardas: {Visuals.CharacterFactory.CharacterHeight} m) · pés a {fit.groundOffset:+0.000;-0.000} m");
            return true;
        }

        /// <summary>Medida do modelo na pose de referência a partir dos vértices deformados (BakeMesh).</summary>
        private struct Fit
        {
            public float rawHeight, scale, groundOffset;
        }

        /// <summary>
        /// Mede a altura real do modelo (vértice mais baixo → mais alto) e calcula a escala para ficar com a altura
        /// dos guardas. As bounds do SkinnedMeshRenderer NÃO servem: o Unity guarda-as com margem
        /// (no VEIL iam de −0,11 m a 1,69 m para uma malha de 1,68 m) e o boneco ficava pequeno de mais.
        /// </summary>
        private static Fit MeasureFit(GameObject model)
        {
            var go = (GameObject)Object.Instantiate(model);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            float minY = float.MaxValue, maxY = float.MinValue;
            var baked = new Mesh();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                Vector3[] verts;
                if (r is SkinnedMeshRenderer smr) { smr.BakeMesh(baked, true); verts = baked.vertices; }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) verts = mf.sharedMesh.vertices;
                else continue;
                foreach (var v in verts)
                {
                    float y = r.transform.TransformPoint(v).y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(go);

            var fit = new Fit { rawHeight = 1f, scale = 1f, groundOffset = 0f };
            if (maxY > minY + 0.01f)
            {
                fit.rawHeight = maxY - minY;
                fit.scale = Visuals.CharacterFactory.CharacterHeight / fit.rawHeight;
                fit.groundOffset = -minY * fit.scale; // pés exatamente no chão
            }
            return fit;
        }

        private static void EnsureFolder()
        {
            Directory.CreateDirectory(Folder);
            string readme = Folder + "/LEIA-ME.txt";
            if (!File.Exists(readme) || File.ReadAllText(readme) != ReadmeText)
            {
                File.WriteAllText(readme, ReadmeText);
                AssetDatabase.ImportAsset(readme);
            }
        }

        // ------------------------------------------------------------------ Dados do gerador (VEIL_rig.json)
        /// <summary>Lê "speeds": {"Walk": 1.5, ...} sem depender de bibliotecas de JSON.</summary>
        private static Dictionary<string, float> ReadSpeeds()
        {
            var result = new Dictionary<string, float>();
            if (!File.Exists(RigJsonPath)) return result;
            string text = File.ReadAllText(RigJsonPath);
            var block = Regex.Match(text, "\"speeds\"\\s*:\\s*\\{([^}]*)\\}");
            if (!block.Success) return result;
            foreach (Match m in Regex.Matches(block.Groups[1].Value, "\"(\\w+)\"\\s*:\\s*([0-9.]+)"))
                result[m.Groups[1].Value] = float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            return result;
        }

        // ------------------------------------------------------------------ Animator Controller
        /// <summary>Dados recolhidos durante a construção (copiados para o CharacterRigInfo do prefab).</summary>
        private class RigData
        {
            public float walkSpeed = 1.45f, runSpeed = 4.6f, crouchSpeed = 1.1f, sneakRunSpeed;
            public bool hasCrouch, hasTurns, hasStartStop, hasLean, hasFidgets, hasAlert;
        }

        private static RigData BuildController(Dictionary<string, AnimationClip> clips, float scale, out string report)
        {
            var info = new RigData();
            AnimationClip Get(string n) => clips.TryGetValue(n, out var c) ? c : null;
            info.hasCrouch = Get("CrouchIdle") != null && Get("CrouchWalk") != null;
            info.hasTurns = Get("TurnLeft") != null && Get("TurnRight") != null;
            info.hasStartStop = Get("StartWalk") != null && Get("StopWalk") != null;
            info.hasLean = Get("LeanLeft") != null && Get("LeanRight") != null;
            info.hasFidgets = Get("IdleLook") != null || Get("IdleShift") != null;
            info.hasAlert = Get("AlertIdle") != null;
            info.sneakRunSpeed = Get("SneakRun") != null ? 3.2f : 0f;
            var speeds = ReadSpeeds();
            if (speeds.TryGetValue("Walk", out var w)) info.walkSpeed = w;
            if (speeds.TryGetValue("Run", out var r)) info.runSpeed = r;
            if (speeds.TryGetValue("CrouchWalk", out var cw)) info.crouchSpeed = cw;
            if (speeds.TryGetValue("SneakRun", out var sr) && Get("SneakRun") != null) info.sneakRunSpeed = sr;

            // As velocidades nativas estão nas unidades do modelo original: com o modelo escalado, o passo no mundo
            // também escala → os limiares da Blend Tree acompanham (sem os pés a deslizar)
            info.walkSpeed *= scale;
            info.runSpeed *= scale;
            info.crouchSpeed *= scale;
            info.sneakRunSpeed *= scale;

            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Turn", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "LocoScale", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter("Alert", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Lean", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Interacting", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("InteractType", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("AttackBack", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("StartMove", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("StopMove", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Fidget", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("IdleVariant", AnimatorControllerParameterType.Int);

            var sm = ctrl.layers[0].stateMachine;
            sm.entryPosition = new Vector3(-200, 0); sm.anyStatePosition = new Vector3(-200, 200);

            // ---- Locomoção: Blend Tree 2D (Turn, Speed) — Idle (↔ postura de combate), rodar, andar, correr
            Motion idleMotion = Get("Idle");
            if (info.hasAlert)
            {
                var idleTree = NewTree(ctrl, "IdleAlert", BlendTreeType.Simple1D, "Alert");
                idleTree.AddChild(Get("Idle"), 0f);
                idleTree.AddChild(Get("AlertIdle"), 1f);
                idleMotion = idleTree;
            }
            var loco = sm.AddState("Locomotion", new Vector3(100, 0));
            loco.speedParameterActive = true;
            loco.speedParameter = "LocoScale";
            loco.iKOnFeet = true;
            loco.motion = LocomotionTree(ctrl, "Locomotion", idleMotion, Get("TurnLeft"), Get("TurnRight"),
                Get("Walk"), info.walkSpeed, Get("Run"), info.runSpeed);
            sm.defaultState = loco;

            AnimatorState sneak = null;
            if (info.hasCrouch)
            {
                sneak = sm.AddState("Sneak", new Vector3(100, -140));
                sneak.speedParameterActive = true;
                sneak.speedParameter = "LocoScale";
                sneak.iKOnFeet = true;
                sneak.motion = LocomotionTree(ctrl, "Sneak", Get("CrouchIdle"), null, null, Get("CrouchWalk"), info.crouchSpeed,
                    Get("SneakRun"), info.sneakRunSpeed > 0f ? info.sneakRunSpeed : 0f);
                Transition(loco, sneak, 0.25f, ("Crouch", AnimatorConditionMode.If, 0f));
                Transition(sneak, loco, 0.25f, ("Crouch", AnimatorConditionMode.IfNot, 0f));
            }

            // ---- Começar / parar de correr (curtas, interrompíveis)
            if (info.hasStartStop)
            {
                var start = sm.AddState("StartMove", new Vector3(380, -60));
                start.motion = Get("StartWalk");
                start.iKOnFeet = true;
                var stop = sm.AddState("StopMove", new Vector3(380, 60));
                stop.motion = Get("StopWalk");
                stop.iKOnFeet = true;
                Transition(loco, start, 0.06f, ("StartMove", AnimatorConditionMode.If, 0f));
                Transition(loco, stop, 0.08f, ("StopMove", AnimatorConditionMode.If, 0f), ("Speed", AnimatorConditionMode.Less, 0.6f));
                ExitTo(start, loco, 0.88f, 0.08f);
                ExitTo(stop, loco, 0.92f, 0.12f);
                Transition(start, stop, 0.08f, ("StopMove", AnimatorConditionMode.If, 0f));
                Transition(stop, start, 0.06f, ("StartMove", AnimatorConditionMode.If, 0f));
                if (sneak != null)
                {
                    Transition(start, sneak, 0.2f, ("Crouch", AnimatorConditionMode.If, 0f));
                    Transition(stop, sneak, 0.2f, ("Crouch", AnimatorConditionMode.If, 0f));
                }
            }

            // ---- Variações de Idle (olhar à volta, ajustar a postura): interrompidas assim que se mexe
            string[] fidgetClips = { "IdleLook", "IdleShift" };
            for (int i = 0; i < fidgetClips.Length; i++)
            {
                var clip = Get(fidgetClips[i]);
                if (clip == null) continue;
                var st = sm.AddState(fidgetClips[i], new Vector3(-120 + i * 220, -260));
                st.motion = clip;
                st.iKOnFeet = true;
                Transition(loco, st, 0.35f, ("Fidget", AnimatorConditionMode.If, 0f), ("IdleVariant", AnimatorConditionMode.Equals, i),
                    ("Speed", AnimatorConditionMode.Less, 0.1f));
                ExitTo(st, loco, 0.95f, 0.3f);
                Transition(st, loco, 0.12f, ("Speed", AnimatorConditionMode.Greater, 0.3f));
                Transition(st, loco, 0.3f, ("Alert", AnimatorConditionMode.Greater, 0.45f));
                if (sneak != null) Transition(st, sneak, 0.25f, ("Crouch", AnimatorConditionMode.If, 0f));
            }

            // ---- Eliminações (frente / costas), ajustadas à duração do golpe do jogo
            var back = Get("StabBack") ?? Get("StabFront");
            if (Get("StabFront") != null)
            {
                var stabF = AddAction(sm, "StabFront", Get("StabFront"), new Vector3(100, 260), 0.42f);
                var stabB = AddAction(sm, "StabBack", back, new Vector3(380, 260), 0.42f);
                AnyTo(sm, stabF, 0.05f, ("Attack", AnimatorConditionMode.If, 0f), ("AttackBack", AnimatorConditionMode.IfNot, 0f));
                AnyTo(sm, stabB, 0.05f, ("Attack", AnimatorConditionMode.If, 0f), ("AttackBack", AnimatorConditionMode.If, 0f));
                ExitTo(stabF, loco, 0.85f, 0.15f);
                ExitTo(stabB, loco, 0.85f, 0.15f);
            }

            // ---- Interações: 0 terminal (teclado), 1 procurar/apanhar, 2 manipular equipamento, 3 porta
            var typing = Get("Typing");
            var interactClips = new[] { typing, Get("Search") ?? typing, Get("Sabotage") ?? typing, Get("UseDoor") ?? Get("Search") ?? typing };
            string[] interactNames = { "InteractTerminal", "InteractSearch", "InteractSabotage", "InteractDoor" };
            for (int i = 0; i < interactClips.Length; i++)
            {
                if (interactClips[i] == null) continue;
                var st = sm.AddState(interactNames[i], new Vector3(-120 + i * 220, 400));
                st.motion = interactClips[i];
                AnyTo(sm, st, 0.2f, ("Interacting", AnimatorConditionMode.If, 0f), ("InteractType", AnimatorConditionMode.Equals, i));
                Transition(st, loco, 0.25f, ("Interacting", AnimatorConditionMode.IfNot, 0f));
            }

            // ---- Reação a um tiro e morte
            if (Get("HitReaction") != null)
            {
                var hit = sm.AddState("Hit", new Vector3(660, 140));
                hit.motion = Get("HitReaction");
                AnyTo(sm, hit, 0.05f, ("Hurt", AnimatorConditionMode.If, 0f));
                ExitTo(hit, loco, 0.6f, 0.2f);
            }
            if (Get("Death") != null)
            {
                var death = sm.AddState("Death", new Vector3(660, 300));
                death.motion = Get("Death");
                AnyTo(sm, death, 0.1f, ("Dead", AnimatorConditionMode.If, 0f));
            }

            // ---- Camada aditiva: inclinação para dentro das curvas
            if (info.hasLean)
            {
                ctrl.AddLayer("Inclinacao");
                var lean = ctrl.layers[1].stateMachine.AddState("Lean", new Vector3(100, 0));
                var tree = NewTree(ctrl, "Lean", BlendTreeType.Simple1D, "Lean");
                tree.AddChild(Get("LeanLeft"), -1f);
                if (Get("LeanNeutral") != null) tree.AddChild(Get("LeanNeutral"), 0f);
                tree.AddChild(Get("LeanRight"), 1f);
                lean.motion = tree;
                lean.writeDefaultValues = false;
            }
            var layers = ctrl.layers;
            layers[0].iKPass = true;   // cabeça a olhar para os guardas / objetos (OnAnimatorIK)
            if (layers.Length > 1)
            {
                layers[1].blendingMode = AnimatorLayerBlendingMode.Additive;
                layers[1].defaultWeight = 1f;
            }
            ctrl.layers = layers;

            EditorUtility.SetDirty(ctrl);
            var found = clips.Keys.OrderBy(k => k).ToList();
            var optional = new[] { "CrouchIdle", "CrouchWalk", "SneakRun", "TurnLeft", "TurnRight", "StartWalk", "StopWalk", "AlertIdle", "IdleLook", "IdleShift",
                "LeanLeft", "LeanRight", "LeanNeutral", "StabFront", "StabBack", "Typing", "Search", "Sabotage", "UseDoor", "HitReaction", "Death" };
            report = $"Animações: {string.Join(", ", found)}\nEm falta (opcionais): {string.Join(", ", optional.Where(o => !clips.ContainsKey(o)))}\n" +
                     $"Velocidades nativas: andar {info.walkSpeed} · correr {info.runSpeed} · agachado {info.crouchSpeed} · furtivo {info.sneakRunSpeed} m/s";
            return info;
        }

        private static BlendTree NewTree(AnimatorController ctrl, string name, BlendTreeType type, string param)
        {
            var tree = new BlendTree { name = name, blendType = type, blendParameter = param, hideFlags = HideFlags.HideInHierarchy, useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            return tree;
        }

        /// <summary>Blend Tree 2D: eixo X = Turn (rodar no sítio), eixo Y = Speed (m/s reais).</summary>
        private static BlendTree LocomotionTree(AnimatorController ctrl, string name, Motion idle,
            AnimationClip turnL, AnimationClip turnR, AnimationClip walk, float walkSpeed, AnimationClip run, float runSpeed)
        {
            var tree = NewTree(ctrl, name, BlendTreeType.FreeformCartesian2D, "Turn");
            tree.blendParameterY = "Speed";
            if (idle != null) tree.AddChild(idle, new Vector2(0f, 0f));
            if (turnL != null) tree.AddChild(turnL, new Vector2(-1f, 0f));
            if (turnR != null) tree.AddChild(turnR, new Vector2(1f, 0f));
            if (walk != null) tree.AddChild(walk, new Vector2(0f, walkSpeed));
            if (run != null && runSpeed > 0f) tree.AddChild(run, new Vector2(0f, runSpeed));
            return tree;
        }

        private static AnimatorState AddAction(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos, float gameplayDuration)
        {
            var st = sm.AddState(name, pos);
            st.motion = clip;
            // o golpe do jogo dura ~0,42 s: a animação acelera para o impacto coincidir com o dano
            st.speed = Mathf.Clamp(clip.length / Mathf.Max(0.1f, gameplayDuration * 1.6f), 1f, 3f);
            return st;
        }

        private static void Transition(AnimatorState from, AnimatorState to, float duration, params (string p, AnimatorConditionMode m, float v)[] conditions)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            foreach (var c in conditions) t.AddCondition(c.m, c.v, c.p);
        }

        private static void AnyTo(AnimatorStateMachine sm, AnimatorState to, float duration, params (string p, AnimatorConditionMode m, float v)[] conditions)
        {
            var t = sm.AddAnyStateTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.canTransitionToSelf = false;
            foreach (var c in conditions) t.AddCondition(c.m, c.v, c.p);
        }

        private static void ExitTo(AnimatorState from, AnimatorState to, float exitTime, float duration)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = duration;
        }

        // ------------------------------------------------------------------ Prefab
        /// <summary>Materiais da personagem gerada (cores em sRGB; o fato não pode desaparecer no escuro).</summary>
        private static readonly Dictionary<string, (Color color, float smooth, float metal)> Palette = new Dictionary<string, (Color, float, float)>
        {
            { "VEIL_Suit",   (new Color(0.34f, 0.39f, 0.47f), 0.22f, 0f) },
            { "VEIL_Vest",   (new Color(0.47f, 0.48f, 0.41f), 0.28f, 0f) },
            { "VEIL_Gear",   (new Color(0.25f, 0.26f, 0.27f), 0.35f, 0f) },
            { "VEIL_Boots",  (new Color(0.30f, 0.24f, 0.19f), 0.45f, 0f) },
            { "VEIL_Sole",   (new Color(0.09f, 0.09f, 0.10f), 0.15f, 0f) },
            { "VEIL_Gloves", (new Color(0.21f, 0.21f, 0.24f), 0.40f, 0f) },
            { "VEIL_Mask",   (new Color(0.24f, 0.26f, 0.30f), 0.18f, 0f) },
            { "VEIL_Skin",   (new Color(0.86f, 0.66f, 0.54f), 0.35f, 0f) },
            { "VEIL_Accent", (new Color(0.86f, 0.13f, 0.12f), 0.30f, 0f) },
            { "VEIL_Eyes",   (new Color(0.05f, 0.05f, 0.06f), 0.85f, 0f) },
            { "VEIL_Metal",  (new Color(0.72f, 0.73f, 0.75f), 0.70f, 1f) },
        };

        private static Material UrpMaterial(string name, Material source)
        {
            var urp = Shader.Find("Universal Render Pipeline/Lit");
            if (urp == null) return source;
            Directory.CreateDirectory(Folder + "/Materials");
            string path = $"{Folder}/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create) mat = new Material(urp) { name = name };
            mat.shader = urp;
            if (Palette.TryGetValue(name, out var p))
            {
                mat.SetColor("_BaseColor", p.color);
                mat.SetFloat("_Smoothness", p.smooth);
                mat.SetFloat("_Metallic", p.metal);
                // a bandana brilha ligeiramente: o jogador reconhece-se mesmo nas zonas mais escuras
                if (name == "VEIL_Accent") { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", new Color(0.32f, 0.03f, 0.03f)); mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            }
            else if (source != null)
            {
                if (source.HasProperty("_MainTex") && source.mainTexture != null) mat.SetTexture("_BaseMap", source.mainTexture);
                if (source.HasProperty("_BaseMap") && source.GetTexture("_BaseMap") != null) mat.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
                if (source.HasProperty("_Color")) mat.SetColor("_BaseColor", source.color);
                if (source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap") != null) { mat.SetTexture("_BumpMap", source.GetTexture("_BumpMap")); mat.EnableKeyword("_NORMALMAP"); }
                mat.SetFloat("_Smoothness", 0.3f);
            }
            if (create) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void BuildPrefab(GameObject model, RigData info, Fit fit)
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = DemoBootstrap.PlayerCharacterResource;
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;

            var anim = root.GetComponent<Animator>() ?? root.AddComponent<Animator>();
            anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Altura de jogo = altura dos guardas (CharacterFactory.CharacterHeight), medida nos vértices reais.
            // Escala UNIFORME só na raiz: o esqueleto, a malha e as animações mantêm as proporções.
            root.transform.localScale = Vector3.one * fit.scale;

            // Materiais URP (os do FBX podem vir com o shader Standard → cor-de-rosa)
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    string key = Palette.Keys.FirstOrDefault(k => m.name.StartsWith(k));
                    if (key != null) mats[i] = UrpMaterial(key, m);
                    else if (!m.shader.name.StartsWith("Universal Render Pipeline")) mats[i] = UrpMaterial(m.name, m);
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) { smr.updateWhenOffscreen = false; smr.quality = SkinQuality.Bone4; }
            }

            var rig = root.GetComponent<CharacterRigInfo>() ?? root.AddComponent<CharacterRigInfo>();
            rig.walkSpeed = info.walkSpeed;
            rig.runSpeed = info.runSpeed;
            rig.crouchSpeed = info.crouchSpeed;
            rig.sneakRunSpeed = info.sneakRunSpeed;
            rig.hasCrouch = info.hasCrouch;
            rig.hasTurns = info.hasTurns;
            rig.hasStartStop = info.hasStartStop;
            rig.hasLean = info.hasLean;
            rig.hasFidgets = info.hasFidgets;
            rig.hasAlert = info.hasAlert;
            rig.measuredHeight = fit.rawHeight * fit.scale;
            rig.groundOffset = fit.groundOffset;
            ComputeKnifeGrip(anim, root.transform, rig);

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
        }

        /// <summary>
        /// Na pose de referência (T-pose): punho fechado, lâmina a sair do lado do polegar (para a frente) e com a face
        /// virada para o pulso — com o braço descontraído a faca aponta para a frente e vê-se bem de cima.
        /// </summary>
        private static void ComputeKnifeGrip(Animator anim, Transform root, CharacterRigInfo rig)
        {
            rig.hasKnifeGrip = false;
            if (!anim.isHuman) return;
            var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            var fore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (hand == null || fore == null) return;
            Vector3 finger = (hand.position - fore.position).normalized;
            Vector3 forward = root.forward;
            forward = (forward - finger * Vector3.Dot(forward, finger)).normalized;
            float s = rig.knifeWorldScale;
            Quaternion knifeRot = Quaternion.LookRotation(forward, -finger);
            Vector3 grip = hand.position + finger * 0.055f + Vector3.down * 0.005f;
            Vector3 knifePos = grip + forward * (0.07f * s);   // o cabo (z = -0,07 no modelo da faca) fica no punho
            rig.knifeLocalPosition = hand.InverseTransformPoint(knifePos);
            rig.knifeLocalRotation = Quaternion.Inverse(hand.rotation) * knifeRot;
            rig.hasKnifeGrip = true;
            float facing = Vector3.SignedAngle(Vector3.forward, ToesForward(anim, root), Vector3.up);
            if (Mathf.Abs(facing) > 20f) Debug.LogWarning($"[VEIL] A personagem parece não olhar para +Z (desvio {facing:F0}°). Verifica a orientação do FBX.");
        }

        private static Vector3 ToesForward(Animator anim, Transform root)
        {
            var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            var lt = anim.GetBoneTransform(HumanBodyBones.LeftToes) ?? anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rt = anim.GetBoneTransform(HumanBodyBones.RightToes) ?? anim.GetBoneTransform(HumanBodyBones.RightFoot);
            var lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rf = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            if (hips == null || lt == null || rt == null || lf == null || rf == null || lt == lf) return root.forward;
            Vector3 d = (lt.position + rt.position) * 0.5f - (lf.position + rf.position) * 0.5f;
            d.y = 0f;
            return d.sqrMagnitude > 1e-6f ? d.normalized : root.forward;
        }

        // ------------------------------------------------------------------ Instruções
        private const string ReadmeText =
@"VEIL — PERSONAGEM 3D
=====================
A personagem do jogador (operacional tático, esqueleto Humanoid com nomes Mixamo) e as suas animações são
geradas pelo Blender em modo background a partir de  Tools/Blender/veil_character.py  (na raiz do projeto).

  Unity:  VEIL > Personagem > Gerar personagem e animações com o Blender (em segundo plano)
  ou na linha de comandos:
     blender -b --factory-startup --python Tools/Blender/veil_character.py -- Assets/VEIL/Character

O gerador escreve aqui Character.fbx, um FBX por animação e VEIL_rig.json (velocidades nativas dos ciclos,
para a velocidade das animações acompanhar a velocidade real e os pés não deslizarem). O importador do Unity
configura tudo sozinho (Humanoid, Animator Controller com Blend Trees e camada aditiva de inclinação,
prefab em Assets/FSM/Resources/VEIL_PlayerCharacter.prefab). No Play, a personagem nova substitui a antiga.

ANIMAÇÕES (nomes dos ficheiros)
  Locomoção:  Idle · Walk · Run · CrouchIdle · CrouchWalk · SneakRun · StartWalk · StopWalk · TurnLeft · TurnRight
  Vida/alerta: IdleLook · IdleShift (variações de Idle) · AlertIdle (postura de combate)
  Inclinação (camada aditiva): LeanLeft · LeanRight · LeanNeutral
  Ações:      StabFront · StabBack · Typing · Search · Sabotage · UseDoor · HitReaction · Death

ALTERNATIVA: MIXAMO
  Podes substituir qualquer ficheiro por uma animação do Mixamo com o mesmo nome
  (Format: FBX for Unity · Skin: Without Skin · 30 fps · In Place). Para trocar também o modelo, usa um
  Character.fbx do Mixamo (T-pose) e apaga VEIL_rig.json (passam a usar-se velocidades por defeito,
  ajustáveis no componente CharacterRigInfo do prefab).
  Se precisares de repetir a configuração: menu  VEIL > Personagem > Reconstruir.
";
    }
}
