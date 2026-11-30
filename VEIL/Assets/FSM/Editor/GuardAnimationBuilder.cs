using System.IO;
using AulaFSM.Enemy;
using AulaFSM.Visuals;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AulaFSM.EditorTools
{
    /// <summary>
    /// Gera (sem interface, também em -batchmode) as animações dos guardas e o Animator Controller:
    ///   Assets/VEIL/Guard/Guard_*.anim            — Idle, Walk, Run, TurnLeft, TurnRight
    ///   Assets/FSM/Resources/VEIL_Guard.controller — Blend Tree 2D (Turn × Speed), sem root motion
    ///
    /// Os guardas são feitos de primitivas com pivôs (CharacterFactory: HipL, HipR, Body, Body/Neck).
    /// Os ciclos de passos são calculados a partir do comprimento da perna: durante o apoio, o pé no chão recua
    /// exatamente à velocidade nativa do ciclo (GuardAnimator.NativeWalkSpeed / NativeRunSpeed) e a anca baixa
    /// L·cos θ — o pé de apoio fica parado no chão (sem "foot sliding") quando o guarda anda a essa velocidade.
    /// Menu: VEIL > Guardas > Reconstruir animações.
    /// </summary>
    public static class GuardAnimationBuilder
    {
        private const string ClipFolder = "Assets/VEIL/Guard";
        private const string ControllerPath = "Assets/FSM/Resources/" + GuardAnimator.ControllerResource + ".controller";
        private const float Fps = 30f;

        [InitializeOnLoadMethod]
        private static void EnsureOnLoad() => EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath) == null)
                Build();
        };

        [MenuItem("VEIL/Guardas/Reconstruir animações", priority = 40)]
        public static void BuildFromMenu() => Build();

        public static void Build()
        {
            Directory.CreateDirectory(ClipFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath));

            const float L = CharacterFactory.LegLength;
            float walkAmp = 22f, runAmp = 35f, turnAmp = 10f;
            // Período tal que, no apoio, o pé recua 2·L·sin(A) em meio ciclo à velocidade nativa
            float walkT = 4f * L * Mathf.Sin(walkAmp * Mathf.Deg2Rad) / GuardAnimator.NativeWalkSpeed;
            float runT = 4f * L * Mathf.Sin(runAmp * Mathf.Deg2Rad) / GuardAnimator.NativeRunSpeed;

            var idle = Save(MakeClip("Guard_Idle", 4f, p => IdlePose(p)));
            var walk = Save(MakeClip("Guard_Walk", walkT, p => StepPose(p, walkAmp, 4f, 2f, 3f, 0f)));
            var run = Save(MakeClip("Guard_Run", runT, p => StepPose(p, runAmp, 12f, 3f, 5f, -8f)));
            var turnL = Save(MakeClip("Guard_TurnLeft", 0.667f, p => TurnPose(p, turnAmp, -1f)));
            var turnR = Save(MakeClip("Guard_TurnRight", 0.667f, p => TurnPose(p, turnAmp, 1f)));

            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Turn", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "LocoScale", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            var tree = new BlendTree
            {
                name = "Locomotion", blendType = BlendTreeType.FreeformCartesian2D,
                blendParameter = "Turn", blendParameterY = "Speed", useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            tree.AddChild(idle, new Vector2(0f, 0f));
            tree.AddChild(turnL, new Vector2(-1f, 0f));
            tree.AddChild(turnR, new Vector2(1f, 0f));
            tree.AddChild(walk, new Vector2(0f, GuardAnimator.NativeWalkSpeed));
            tree.AddChild(run, new Vector2(0f, GuardAnimator.NativeRunSpeed));

            var sm = ctrl.layers[0].stateMachine;
            var loco = sm.AddState("Locomotion", new Vector3(250f, 0f));
            loco.motion = tree;
            loco.speedParameterActive = true;
            loco.speedParameter = "LocoScale";
            sm.defaultState = loco;

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log($"[VEIL] Animações dos guardas → {ControllerPath} (andar {walkT:F3} s @ {GuardAnimator.NativeWalkSpeed} m/s, correr {runT:F3} s @ {GuardAnimator.NativeRunSpeed} m/s)");
        }

        // ------------------------------------------------------------------ Poses
        private struct Pose
        {
            public float hipL, hipR;        // rotação das pernas (X, graus; + = pé para trás)
            public float hipY;              // altura das ancas e do corpo
            public float pitch, roll, yaw;  // corpo
            public float neckYaw, neckPitch;
        }

        /// <summary>Parado: respiração, transferência de peso e olhar à volta devagar.</summary>
        private static Pose IdlePose(float p)
        {
            float w = 2f * Mathf.PI * p;
            return new Pose
            {
                hipY = CharacterFactory.HipHeight - 0.012f * (1f - Mathf.Cos(2f * w)) * 0.5f,
                pitch = 1.5f + 0.8f * Mathf.Sin(2f * w),
                roll = 1.6f * Mathf.Sin(w),
                yaw = 2f * Mathf.Sin(w + 0.6f),
                neckYaw = 18f * Mathf.Sin(w),
                neckPitch = 2f * Mathf.Sin(2f * w + 1f)
            };
        }

        /// <summary>
        /// Passada: perna em "dente de serra" (apoio linear → o pé no chão recua a velocidade constante;
        /// balanço suave), anca a L·cos θ da perna de apoio, inclinação para a frente e balanço lateral.
        /// </summary>
        private static Pose StepPose(float p, float amp, float lean, float roll, float yaw, float neckPitch)
        {
            float l = Leg(p), r = Leg(p + 0.5f);
            float stance = p < 0.5f ? l : r;
            float w = 2f * Mathf.PI * p;
            return new Pose
            {
                hipL = amp * l,
                hipR = amp * r,
                hipY = CharacterFactory.LegLength * Mathf.Cos(amp * stance * Mathf.Deg2Rad) + (CharacterFactory.HipHeight - CharacterFactory.LegLength),
                pitch = lean,
                roll = roll * Mathf.Sin(w),
                yaw = -yaw * Mathf.Sin(w),
                neckYaw = yaw * 0.6f * Mathf.Sin(w),
                neckPitch = neckPitch
            };
        }

        /// <summary>Rodar no sítio: passos curtos, ombros a antecipar a direção.</summary>
        private static Pose TurnPose(float p, float amp, float dir)
        {
            var pose = StepPose(p, amp, 3f, 1.5f, 0f, 0f);
            pose.yaw = 10f * dir;
            pose.neckYaw = 14f * dir;
            pose.roll += 2f * dir;
            return pose;
        }

        /// <summary>−1 (pé à frente) → +1 (pé atrás) em linha reta durante o apoio; regresso suave no balanço.</summary>
        private static float Leg(float p)
        {
            p = Mathf.Repeat(p, 1f);
            if (p < 0.5f) return Mathf.Lerp(-1f, 1f, p / 0.5f);
            float s = (p - 0.5f) / 0.5f;
            return Mathf.Lerp(1f, -1f, s * s * (3f - 2f * s));
        }

        // ------------------------------------------------------------------ Clipes
        private static AnimationClip MakeClip(string name, float length, System.Func<float, Pose> poseAt)
        {
            int n = Mathf.Max(12, Mathf.RoundToInt(length * Fps));
            var curves = new Curves();
            for (int i = 0; i <= n; i++)
            {
                float t = length * i / n;
                var pose = poseAt((float)i / n);
                curves.Rot("HipL", t, new Vector3(pose.hipL, 0f, 0f));
                curves.Rot("HipR", t, new Vector3(pose.hipR, 0f, 0f));
                curves.Pos("HipL", t, new Vector3(-0.17f, pose.hipY, 0f));
                curves.Pos("HipR", t, new Vector3(0.17f, pose.hipY, 0f));
                curves.Pos("Body", t, new Vector3(0f, pose.hipY, 0f));
                curves.Rot("Body", t, new Vector3(pose.pitch, pose.yaw, pose.roll));
                curves.Rot("Body/Neck", t, new Vector3(pose.neckPitch, pose.neckYaw, 0f));
            }
            var clip = new AnimationClip { name = name, frameRate = Fps };
            curves.ApplyTo(clip);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        private static AnimationClip Save(AnimationClip clip)
        {
            string path = $"{ClipFolder}/{clip.name}.anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        /// <summary>Acumula curvas de posição/rotação (quaterniões contínuos) por caminho.</summary>
        private class Curves
        {
            private readonly System.Collections.Generic.Dictionary<(string, string), AnimationCurve> _c =
                new System.Collections.Generic.Dictionary<(string, string), AnimationCurve>();
            private readonly System.Collections.Generic.Dictionary<string, Quaternion> _lastQ =
                new System.Collections.Generic.Dictionary<string, Quaternion>();

            private void Key(string path, string prop, float t, float v)
            {
                if (!_c.TryGetValue((path, prop), out var curve)) _c[(path, prop)] = curve = new AnimationCurve();
                curve.AddKey(t, v);
            }

            public void Pos(string path, float t, Vector3 p)
            {
                Key(path, "m_LocalPosition.x", t, p.x);
                Key(path, "m_LocalPosition.y", t, p.y);
                Key(path, "m_LocalPosition.z", t, p.z);
            }

            public void Rot(string path, float t, Vector3 euler)
            {
                var q = Quaternion.Euler(euler);
                if (_lastQ.TryGetValue(path, out var prev) && Quaternion.Dot(prev, q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                _lastQ[path] = q;
                Key(path, "m_LocalRotation.x", t, q.x);
                Key(path, "m_LocalRotation.y", t, q.y);
                Key(path, "m_LocalRotation.z", t, q.z);
                Key(path, "m_LocalRotation.w", t, q.w);
            }

            public void ApplyTo(AnimationClip clip)
            {
                foreach (var kv in _c)
                {
                    var curve = kv.Value;
                    for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
                    clip.SetCurve(kv.Key.Item1, typeof(Transform), kv.Key.Item2, curve);
                }
                clip.EnsureQuaternionContinuity();
            }
        }
    }
}
