using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public enum Sfx { Shot, ShotHeavy, Melee, Turret, Explode, ExplodeBig, Mine, Construct, Click, Error }
    public enum Alert { UnderAttack, StructureComplete, UnitReady, WaveIncoming, NotEnough, Victory, Defeat }

    /// <summary>
    /// Sound effects, alert stings and music. Clips live in Resources/Audio/&lt;Folder&gt;/; each folder can
    /// hold several variations, one is picked at random. Missing clips are simply silent.
    /// Combat sounds are 3D, capped in number and rate-limited per type, and only play near the screen.
    /// </summary>
    public class Audio : MonoBehaviour
    {
        public static Audio I;

        const int PoolSize = 24;
        const int MaxSimultaneous = 12;
        readonly List<AudioSource> pool = new List<AudioSource>();
        AudioSource ui, music;
        readonly Dictionary<string, AudioClip[]> clips = new Dictionary<string, AudioClip[]>();
        readonly Dictionary<Sfx, float> lastPlayed = new Dictionary<Sfx, float>();
        readonly Dictionary<Alert, float> lastAlert = new Dictionary<Alert, float>();
        string musicKey;

        // volumes are read from PlayerPrefs once and cached; writes go to PlayerPrefs but are only flushed
        // to disk when the app pauses or quits, so dragging a slider doesn't hit the disk every frame
        static float master = -1f, musicVol = -1f, effectsVol = -1f;

        static void LoadVolumes()
        {
            if (master >= 0f) return;
            master = PlayerPrefs.GetFloat("vol_master", 0.8f);
            musicVol = PlayerPrefs.GetFloat("vol_music", 0.5f);
            effectsVol = PlayerPrefs.GetFloat("vol_fx", 0.8f);
        }

        /// <summary>Raised whenever a volume changes, so every slider showing it can update.</summary>
        public static event System.Action VolumesChanged;

        public static float Master { get { LoadVolumes(); return master; } set { LoadVolumes(); master = value; PlayerPrefs.SetFloat("vol_master", value); Apply(); } }
        public static float MusicVol { get { LoadVolumes(); return musicVol; } set { LoadVolumes(); musicVol = value; PlayerPrefs.SetFloat("vol_music", value); Apply(); } }
        public static float EffectsVol { get { LoadVolumes(); return effectsVol; } set { LoadVolumes(); effectsVol = value; PlayerPrefs.SetFloat("vol_fx", value); Apply(); } }

        static void Apply()
        {
            AudioListener.volume = Master;
            if (I != null && I.music != null) I.music.volume = MusicVol;
            VolumesChanged?.Invoke();
        }

        void OnApplicationPause(bool paused) { if (paused) PlayerPrefs.Save(); }
        void OnApplicationQuit() => PlayerPrefs.Save();

        // minimum seconds between two sounds of one type, and their base volume
        static float Cooldown(Sfx s)
        {
            switch (s)
            {
                case Sfx.Shot: return 0.07f;
                case Sfx.ShotHeavy: return 0.15f;
                case Sfx.Melee: return 0.1f;
                case Sfx.Turret: return 0.12f;
                case Sfx.Explode: return 0.08f;
                case Sfx.ExplodeBig: return 0.25f;
                case Sfx.Mine: return 0.35f;
                case Sfx.Construct: return 0.5f;
                default: return 0.03f;
            }
        }

        static float BaseVolume(Sfx s)
        {
            switch (s)
            {
                case Sfx.Shot: return 0.35f;
                case Sfx.Mine: return 0.3f;
                case Sfx.Construct: return 0.35f;
                case Sfx.ExplodeBig: return 0.9f;
                default: return 0.6f;
            }
        }

        void Awake()
        {
            I = this;
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Sfx " + i);
                go.transform.SetParent(transform, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 0.75f;          // mostly 3D, a bit of 2D so far sounds don't vanish under a high camera
                a.rolloffMode = AudioRolloffMode.Linear;
                a.minDistance = 8f; a.maxDistance = 70f;
                a.dopplerLevel = 0f;
                pool.Add(a);
            }
            ui = gameObject.AddComponent<AudioSource>();
            ui.playOnAwake = false; ui.spatialBlend = 0f;
            music = gameObject.AddComponent<AudioSource>();
            music.playOnAwake = false; music.loop = true; music.spatialBlend = 0f;
            Apply();
        }

        AudioClip Pick(string folder)
        {
            if (!clips.TryGetValue(folder, out var arr))
            {
                arr = Resources.LoadAll<AudioClip>("Audio/" + folder);
                clips[folder] = arr;
            }
            return arr.Length == 0 ? null : arr[Random.Range(0, arr.Length)];
        }

        /// <summary>A world sound. Ignored when off screen, on cooldown or when too many are already playing.</summary>
        public static void Play(Sfx s, Vector3 pos)
        {
            if (I == null) return;
            I.PlayAt(s, pos);
        }

        void PlayAt(Sfx s, Vector3 pos)
        {
            float now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(s, out var t) && now - t < Cooldown(s)) return;
            if (!NearScreen(pos)) return;
            if (World.I != null && World.I.fog != null && World.I.fog.enabled && !World.I.fog.IsVisible(pos)) return;
            int busy = 0; AudioSource free = null;
            foreach (var a in pool) { if (a.isPlaying) busy++; else if (free == null) free = a; }
            if (busy >= (QualityTier.Current == Tier.Low ? 8 : MaxSimultaneous) || free == null) return;
            var clip = Pick("Sfx/" + s);
            if (clip == null) return;
            lastPlayed[s] = now;
            free.transform.position = pos;
            free.clip = clip;
            free.volume = BaseVolume(s) * EffectsVol;
            free.pitch = Random.Range(0.92f, 1.08f);
            free.Play();
        }

        static bool NearScreen(Vector3 pos)
        {
            var cam = CameraRig.I != null ? CameraRig.I.cam : Camera.main;
            if (cam == null) return true;
            var vp = cam.WorldToViewportPoint(pos);
            return vp.z > 0f && vp.x > -0.25f && vp.x < 1.25f && vp.y > -0.25f && vp.y < 1.25f;
        }

        public static void UI(Sfx s = Sfx.Click)
        {
            if (I == null) return;
            var clip = I.Pick("Sfx/" + s);
            if (clip != null) I.ui.PlayOneShot(clip, 0.6f * EffectsVol);
        }

        /// <summary>A short voice-free sting for an alert. Each alert has its own cooldown so it never spams.</summary>
        public static void Sting(Alert a)
        {
            if (I == null) return;
            float now = Time.unscaledTime;
            float cd = a == Alert.UnderAttack ? 8f : a == Alert.NotEnough ? 1.5f : 0.6f;
            if (I.lastAlert.TryGetValue(a, out var t) && now - t < cd) return;
            I.lastAlert[a] = now;
            var clip = I.Pick("Alerts/" + a);
            if (clip != null) I.ui.PlayOneShot(clip, 0.8f * EffectsVol);
        }

        /// <summary>"Menu" or "Game". Keeps playing if that track is already on.</summary>
        public static void Music(string key)
        {
            if (I == null || I.musicKey == key) return;
            I.musicKey = key;
            var clip = I.Pick("Music/" + key);
            I.music.Stop();
            if (clip == null) return;
            I.music.clip = clip;
            I.music.volume = MusicVol;
            I.music.Play();
        }
    }
}
