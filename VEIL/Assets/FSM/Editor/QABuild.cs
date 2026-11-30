using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AulaFSM.EditorTools
{
    /// <summary>
    /// Build de desenvolvimento usada para validar o jogo automaticamente (ver QA/VeilQA.cs).
    /// Linha de comandos:
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod AulaFSM.EditorTools.QABuild.Build -qaBuildPath C:\pasta\VEIL.exe
    /// Também disponível no menu FSM > Build de QA.
    /// </summary>
    public static class QABuild
    {
        [MenuItem("FSM/Build de QA (desenvolvimento)", priority = 20)]
        public static void BuildFromMenu()
        {
            string path = EditorUtility.SaveFilePanel("Build de QA", "", "VEIL", "exe");
            if (!string.IsNullOrEmpty(path)) Run(path);
        }

        public static void Build()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-qaBuildPath");
            string path = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Builds/QA/VEIL.exe";
            // Em batchmode o EditorApplication.delayCall do importador não corre antes deste método:
            // gerar já o Animator Controller e o prefab da personagem (se existirem FBX em Assets/VEIL/Character)
            for (int attempt = 0; attempt < 3 && !VeilCharacterImporter.Build(true); attempt++) AssetDatabase.Refresh();
            GuardAnimationBuilder.Build(); // Animator Controller e animações dos guardas
            bool ok = Run(path);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Run(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            Debug.Log($"[QA] Build {report.summary.result} → {path} ({report.summary.totalErrors} erros)");
            return report.summary.result == BuildResult.Succeeded;
        }
    }
}
