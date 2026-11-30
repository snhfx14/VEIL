using UnityEngine;

namespace AulaFSM.Player
{
    /// <summary>
    /// Dados do modelo 3D da personagem (gerados pelo importador em Assets/VEIL/Character, editáveis no prefab):
    /// velocidades "nativas" das animações, para que a velocidade de reprodução acompanhe a velocidade REAL
    /// do jogador (sem os pés a deslizar), que animações opcionais existem e onde a faca fica na mão.
    /// </summary>
    public class CharacterRigInfo : MonoBehaviour
    {
        [Header("Velocidade a que cada animação foi gravada (m/s)")]
        public float walkSpeed = 1.45f;
        public float runSpeed = 4.6f;
        public float crouchSpeed = 1.1f;
        [Tooltip("0 = não existe animação de corrida furtiva (agacha só parado/devagar).")]
        public float sneakRunSpeed = 0f;

        [Header("Animações opcionais encontradas")]
        public bool hasCrouch;
        public bool hasStartStop;
        public bool hasTurns;
        [Tooltip("Camada aditiva de inclinação nas curvas (LeanLeft/LeanRight).")]
        public bool hasLean;
        [Tooltip("Variações de Idle (IdleLook / IdleShift).")]
        public bool hasFidgets;
        [Tooltip("Postura de combate (AlertIdle).")]
        public bool hasAlert;

        [Header("Escala e apoio no chão (calculados pelo importador a partir dos vértices reais)")]
        [Tooltip("Altura real da personagem já escalada (m). Deve coincidir com a dos guardas.")]
        public float measuredHeight;
        [Tooltip("Deslocamento vertical para os pés (vértice mais baixo) ficarem exatamente no chão.")]
        public float groundOffset;

        [Header("Faca na mão direita (calculado na pose de referência)")]
        public bool hasKnifeGrip;
        public Vector3 knifeLocalPosition;
        public Quaternion knifeLocalRotation = Quaternion.identity;
        [Tooltip("Escala da faca no mundo (o modelo da faca mede ~0,78 m à escala 1; a personagem procedimental usa 1,35).")]
        public float knifeWorldScale = 0.55f;
    }
}
