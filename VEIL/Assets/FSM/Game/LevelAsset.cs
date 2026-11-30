using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Um nível da campanha guardado como ScriptableObject (Assets/FSM/Resources/Levels/OPxx_*.asset):
    /// mapa, salas, percursos, dificuldade e missão — tudo editável no Inspector e independente dos outros níveis.
    /// </summary>
    [CreateAssetMenu(fileName = "OP00_Nivel", menuName = "VEIL/Nível da campanha")]
    public class LevelAsset : ScriptableObject
    {
        [Tooltip("Posição na campanha (1 = primeiro).")]
        public int order;
        [Tooltip("Versão do conteúdo predefinido; assets mais antigos são atualizados pelo editor.")]
        public int version;
        public LevelData data = new LevelData();
    }
}
