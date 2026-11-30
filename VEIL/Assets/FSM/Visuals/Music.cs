using UnityEngine;

namespace AulaFSM.Visuals
{
    /// <summary>
    /// Música ambiente procedimental (gerada por código, sem ficheiros de áudio):
    /// um "drone" grave com batimento lento, pulsação tipo batimento cardíaco, vento filtrado
    /// e "pings" de sonar esparsos — tensão discreta, em ciclo de 32 s.
    /// Sobrevive às mudanças de cena (não recomeça ao reiniciar o nível).
    /// </summary>
    public class Music : MonoBehaviour
    {
        private const int Rate = 22050;
        private const float Length = 32f;

        private static Music _instance;
        private static float _volume = 0.55f;
        private AudioSource _source;
        private float _fade;

        public static float Volume
        {
            get => _volume;
            set
            {
                _volume = Mathf.Clamp01(value);
                if (_instance != null && _instance._source != null) _instance._source.volume = _volume * _instance._fade * 0.6f;
            }
        }

        /// <summary>Garante que a música está a tocar (chamado pelo GameManager).</summary>
        public static void EnsurePlaying()
        {
            if (_instance != null) return;
            var go = new GameObject("Music");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Music>();
        }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.clip = Build();
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.playOnAwake = false;
            _source.volume = 0f;
            _source.Play();
        }

        private void Update()
        {
            _fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime * 0.4f); // entra devagar
            _source.volume = _volume * _fade * 0.6f;
        }

        private static AudioClip Build()
        {
            int n = Mathf.RoundToInt(Length * Rate);
            int fade = Rate / 4;
            var data = new float[n + fade]; // gera um pouco a mais para fechar o ciclo sem cortes
            var rng = new System.Random(2011);
            float lp = 0f, lp2 = 0f;
            const float twoPi = Mathf.PI * 2f;

            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                // Drone: Lá grave (55 Hz) com batimento + quinta, a respirar com um LFO de 16 s
                float breathe = 0.65f + 0.35f * Mathf.Sin(twoPi * t / 16f);
                float drone = (Mathf.Sin(twoPi * 55f * t) + Mathf.Sin(twoPi * 55.35f * t)) * 0.18f
                            + Mathf.Sin(twoPi * 82.4f * t) * 0.07f * (0.5f + 0.5f * Mathf.Sin(twoPi * t / 8f))
                            + Mathf.Sin(twoPi * 110f * t) * 0.025f;
                drone *= breathe;

                // Pulsação: duas batidas graves a cada 2 s (tum-tum)
                float beat = (t % Length) % 2f;
                float pulse = 0f;
                for (int k = 0; k < 2; k++)
                {
                    float bt = beat - k * 0.28f;
                    if (bt >= 0f && bt < 0.5f) pulse += Mathf.Sin(twoPi * (48f - 20f * bt) * bt) * Mathf.Exp(-bt * 14f) * (k == 0 ? 0.32f : 0.2f);
                }

                // Vento: ruído filtrado com ondulação lenta
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.02f;
                lp2 += (lp - lp2) * 0.05f;
                float wind = lp2 * 1.6f * (0.4f + 0.6f * (0.5f + 0.5f * Mathf.Sin(twoPi * t / 32f + 1.3f)));

                // Sonar: ping agudo com eco, duas vezes por ciclo
                float ping = 0f;
                foreach (float start in new[] { 5f, 21f })
                    for (int e = 0; e < 3; e++)
                    {
                        float pt = (t % Length) - start - e * 0.42f;
                        if (pt >= 0f && pt < 2.5f) ping += Mathf.Sin(twoPi * 1318.5f * pt) * Mathf.Exp(-pt * 3.2f) * 0.05f * Mathf.Pow(0.45f, e);
                    }

                data[i] = Mathf.Clamp(drone + pulse + wind + ping, -1f, 1f);
            }

            // Ciclo sem estalos: o excedente (continuação natural do fim) funde-se com o início
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                data[i] = data[i] * k + data[n + i] * (1f - k);
            }
            System.Array.Resize(ref data, n);

            var clip = AudioClip.Create("VeilAmbient", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
