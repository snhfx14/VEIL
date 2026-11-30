using System.Linq;
using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Campanha: lê os LevelAssets de Resources/Levels (ordenados). Se não existirem, ou forem de uma
    /// versão antiga do jogo, usa os níveis predefinidos de CampaignLibrary.
    /// </summary>
    public static class Campaign
    {
        public const string ResourceFolder = "Levels";
        private static LevelData[] _levels;

        public static LevelData[] Levels
        {
            get
            {
                if (_levels != null) return _levels;
                var assets = Resources.LoadAll<LevelAsset>(ResourceFolder);
                if (assets != null && assets.Length == CampaignLibrary.LevelCount && assets.All(a => a.version == CampaignLibrary.Version && a.data != null))
                    _levels = assets.OrderBy(a => a.order).Select(a => a.data).ToArray();
                else
                    _levels = CampaignLibrary.Defaults();
                return _levels;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => _levels = null;
    }
}
