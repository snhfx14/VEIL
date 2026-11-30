using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AulaFSM.EditorTools
{
    /// <summary>
    /// Cria automaticamente a cena "Assets/Scenes/FSM_Demo.unity" (se não existir)
    /// e coloca-a em primeiro lugar nas Build Settings.
    /// Menu: FSM > Criar/Abrir Cena Demo
    /// </summary>
    [InitializeOnLoad]
    public static class FSMDemoSceneCreator
    {
        private const string ScenePath = "Assets/Scenes/FSM_Demo.unity";

        static FSMDemoSceneCreator()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                EnsureMaterials();
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                    CreateScene(openAfter: false);
            };
        }

        /// <summary>
        /// Guarda os materiais base (opaco e transparente) numa pasta Resources para serem incluídos na Build.
        /// Sem isto, numa Build os objetos criados por código ficavam cor-de-rosa (shader removido).
        /// </summary>
        public static void EnsureMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            System.IO.Directory.CreateDirectory("Assets/FSM/Resources");

            string opaque = "Assets/FSM/Resources/" + Visuals.Gfx.OpaqueResource + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(opaque) == null)
                AssetDatabase.CreateAsset(new Material(shader), opaque);

            string transparent = "Assets/FSM/Resources/" + Visuals.Gfx.TransparentResource + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(transparent) == null)
            {
                var mat = new Material(shader);
                Visuals.Gfx.ConfigureTransparent(mat);
                AssetDatabase.CreateAsset(mat, transparent);
            }
            // Tipos de guarda editáveis no Inspector
            string guardTypes = "Assets/FSM/Resources/" + Enemy.GuardTypeSettings.ResourceName + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Enemy.GuardTypeSettings>(guardTypes) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<Enemy.GuardTypeSettings>(), guardTypes);

            EnsureCampaignAssets();

            string glow = "Assets/FSM/Resources/" + Visuals.Gfx.GlowResource + ".mat";
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null && AssetDatabase.LoadAssetAtPath<Material>(glow) == null)
            {
                var mat = new Material(unlit);
                Visuals.Gfx.ConfigureTransparent(mat);
                AssetDatabase.CreateAsset(mat, glow);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Um ScriptableObject por nível em Assets/FSM/Resources/Levels (OP01_Armazem.asset …), editáveis no Inspector.
        /// Só são (re)criados quando faltam ou quando a versão do conteúdo predefinido muda — as edições feitas
        /// no Inspector mantêm-se enquanto a versão for a mesma.
        /// </summary>
        public static void EnsureCampaignAssets(bool force = false)
        {
            const string folder = "Assets/FSM/Resources/" + Campaign.ResourceFolder;
            System.IO.Directory.CreateDirectory(folder);
            var defaults = CampaignLibrary.Defaults();
            var existing = AssetDatabase.FindAssets("t:LevelAsset", new[] { folder })
                .Select(g => AssetDatabase.LoadAssetAtPath<LevelAsset>(AssetDatabase.GUIDToAssetPath(g))).Where(a => a != null).ToList();
            bool upToDate = !force && existing.Count == defaults.Length && existing.All(a => a.version == CampaignLibrary.Version);
            if (upToDate) return;

            foreach (var a in existing) AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(a));
            for (int i = 0; i < defaults.Length; i++)
            {
                var asset = ScriptableObject.CreateInstance<LevelAsset>();
                asset.order = i + 1;
                asset.version = CampaignLibrary.Version;
                asset.data = defaults[i];
                string safe = new string(defaults[i].Name.Normalize(System.Text.NormalizationForm.FormD)
                    .Where(ch => char.IsLetterOrDigit(ch) && ch < 128).ToArray());
                AssetDatabase.CreateAsset(asset, $"{folder}/OP{i + 1:00}_{safe}.asset");
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[VEIL] Campanha: {defaults.Length} níveis criados em {folder} (versão {CampaignLibrary.Version}).");
        }

        [MenuItem("VEIL/Campanha/Repor níveis predefinidos", priority = 30)]
        public static void ResetCampaign()
        {
            if (EditorUtility.DisplayDialog("Repor níveis", "Substituir os assets dos níveis pelos predefinidos? As edições feitas no Inspector perdem-se.", "Repor", "Cancelar"))
                EnsureCampaignAssets(true);
        }

        [MenuItem("FSM/Criar ou Abrir Cena Demo", priority = 0)]
        public static void OpenOrCreate()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                CreateScene(openAfter: false);

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static void CreateScene(bool openAfter)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Additive);
            var bootstrap = new GameObject("FSM Demo (constrói o nível)");
            bootstrap.AddComponent<DemoBootstrap>();
            SceneManager.MoveGameObjectToScene(bootstrap, scene);

            System.IO.Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(scene, true);
            AddToBuildSettingsFirst();
            Debug.Log($"[FSM] Cena criada em {ScenePath} e adicionada às Build Settings. Abre-a e carrega em Play!");

            if (openAfter) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static void AddToBuildSettingsFirst()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
