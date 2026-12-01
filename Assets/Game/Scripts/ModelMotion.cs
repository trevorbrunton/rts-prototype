using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace RTS
{
    /// <summary>
    /// Light motion for models: a walk bob, recoil when firing and a turret head that tracks its target.
    /// When the model ships with idle, walk and attack clips they are played instead of the bob,
    /// through a small Playables mixer so no Animator Controller asset is needed.
    /// </summary>
    public class ModelMotion : MonoBehaviour
    {
        public Transform body;        // the part that bobs and recoils
        public Transform head;        // optional part that turns to the target
        public float bobHeight = 0.06f, bobRate = 9f;
        Vector3 bodyBase;
        float phase, recoil, attackPulse;
        Quaternion headBase, headOffset;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        int idleIx = -1, walkIx = -1, attackIx = -1, count;

        public bool Animated => count > 0;

        public void Init(Transform body, Transform head, string clipPath)
        {
            this.body = body; this.head = head;
            if (body != null) bodyBase = body.localPosition;
            if (head != null) { headBase = head.localRotation; headOffset = Quaternion.Inverse(transform.rotation) * head.rotation; }
            phase = Random.value * 10f;
            if (body != null && !string.IsNullOrEmpty(clipPath)) TrySetupClips(clipPath);
        }

        // idle, walk and attack clips per model path, looked up once per model rather than once per unit spawned
        static readonly System.Collections.Generic.Dictionary<string, (AnimationClip, AnimationClip, AnimationClip)> clipCache =
            new System.Collections.Generic.Dictionary<string, (AnimationClip, AnimationClip, AnimationClip)>();

        static (AnimationClip idle, AnimationClip walk, AnimationClip attack) ClipsFor(string path)
        {
            if (clipCache.TryGetValue(path, out var c)) return c;
            var clips = Resources.LoadAll<AnimationClip>(path);
            c = clips == null || clips.Length == 0 ? (null, null, null)
                : (Find(clips, "idle_gun", "idle"), Find(clips, "walk_gun", "walk", "run"), Find(clips, "shoot_small", "shoot", "punch", "bite_front", "attack", "weapon"));
            clipCache[path] = c;
            return c;
        }

        void TrySetupClips(string path)
        {
            var (idle, walk, attack) = ClipsFor(path);
            if (idle == null && walk == null) return;
            var animator = body.GetComponentInChildren<Animator>();
            if (animator == null) animator = body.GetChild(0).gameObject.AddComponent<Animator>();
            graph = PlayableGraph.Create("RTS model");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            AnimationPlayableOutput.Create(graph, "anim", animator).SetSourcePlayable(mixer);
            void Add(AnimationClip c, ref int ix)
            {
                if (c == null) return;
                ix = count;
                var p = AnimationClipPlayable.Create(graph, c);
                p.SetApplyFootIK(false);
                graph.Connect(p, 0, mixer, count++);
            }
            Add(idle ?? walk, ref idleIx);
            Add(walk, ref walkIx);
            Add(attack, ref attackIx);
            mixer.SetInputWeight(0, 1f);
            graph.Play();
        }

        /// <summary>Best clip for any of the words: an exact name (after "Armature|") wins over a prefix, which wins over a substring.</summary>
        static AnimationClip Find(AnimationClip[] clips, params string[] words)
        {
            AnimationClip best = null; int bestScore = 0;
            for (int w = 0; w < words.Length; w++)
                foreach (var c in clips)
                {
                    if (c.name.StartsWith("__preview")) continue;
                    string n = c.name.ToLowerInvariant();
                    int bar = n.LastIndexOf('|');
                    if (bar >= 0) n = n.Substring(bar + 1);
                    int score = n == words[w] ? 300 : n.StartsWith(words[w]) ? 200 : n.Contains(words[w]) ? 100 : 0;
                    if (score == 0) continue;
                    score -= w * 10;   // earlier words are preferred
                    if (score > bestScore) { bestScore = score; best = c; }
                }
            return best;
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        public void Fire()
        {
            recoil = 1f; attackPulse = 0.6f;
            if (Animated && attackIx >= 0) mixer.GetInput(attackIx).SetTime(0);
        }

        /// <summary>Called every frame by the owner with its movement state and an optional aim point.</summary>
        public void Tick(bool moving, Vector3? aim, float dt)
        {
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 6f);
            attackPulse = Mathf.Max(0f, attackPulse - dt);
            if (Animated)
            {
                float wWalk = moving && walkIx >= 0 ? 1f : 0f;
                float wAtt = attackPulse > 0f && attackIx >= 0 ? 1f : 0f;
                if (wAtt > 0f) wWalk = 0f;
                for (int i = 0; i < count; i++)
                {
                    // loop idle and walk by wrapping their time; the attack clip plays once per shot
                    var p = (AnimationClipPlayable)mixer.GetInput(i);
                    float len = p.GetAnimationClip().length;
                    if (i != attackIx && len > 0f && p.GetTime() > len) p.SetTime(p.GetTime() % len);
                    float target = i == attackIx ? wAtt : i == walkIx ? wWalk : (wWalk + wAtt > 0f ? 0f : 1f);
                    mixer.SetInputWeight(i, Mathf.MoveTowards(mixer.GetInputWeight(i), target, dt * 8f));
                }
            }
            else if (body != null)
            {
                if (moving) phase += dt * bobRate;
                float bob = moving ? Mathf.Abs(Mathf.Sin(phase)) * bobHeight : 0f;
                body.localPosition = bodyBase + new Vector3(0, bob, -recoil * 0.12f);
            }
            if (head != null)
            {
                if (aim.HasValue)
                {
                    Vector3 d = aim.Value - head.position; d.y = 0;
                    if (d.sqrMagnitude > 0.01f)
                    {
                        var want = Quaternion.LookRotation(d) * headOffset;
                        head.rotation = Quaternion.RotateTowards(head.rotation, want, 240f * dt);
                    }
                }
                else head.localRotation = Quaternion.RotateTowards(head.localRotation, headBase, 60f * dt);
            }
        }
    }
}
