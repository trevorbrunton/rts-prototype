using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace RTS
{
    /// <summary>
    /// Frame-time readout (F8 toggles it) and a recorder used by the stress test.
    /// Shows FPS, average and worst frame over the last second, unit count and draw-relevant counts.
    /// </summary>
    public class PerfMonitor : MonoBehaviour
    {
        public static PerfMonitor I;
        public static bool Visible;

        readonly float[] window = new float[120];
        int wi, wn;
        Text label;
        float refresh;

#if DEBUG
        // recording for the stress test
        readonly List<float> recorded = new List<float>(8192);   // preallocated so recording doesn't allocate mid-benchmark
        bool recording;

#endif

        void Awake()
        {
            I = this;
            var canvasGo = new GameObject("Perf", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var c = canvasGo.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 100;
            var cs = canvasGo.AddComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920, 1080);
            cs.matchWidthOrHeight = 1f;
            var t = UI.UIKit.Label(canvasGo.transform, "Readout", "", 22, Color.white, TextAnchor.UpperRight, FontStyle.Bold);
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = t.rectTransform.pivot = new Vector2(1, 1);
            t.rectTransform.sizeDelta = new Vector2(520, 120);
            t.rectTransform.anchoredPosition = new Vector2(-180, -96);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.9f); sh.effectDistance = new Vector2(2, -2);
            label = t;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8)) Visible = !Visible;
#if DEBUG
            // development builds and the editor: F9 drops a 100-a-side battle near the middle of the map
            if (Debug.isDebugBuild && Input.GetKeyDown(KeyCode.F9) && GameManager.I.state == GameState.Playing) { DevHooks.StressBattle(100); Visible = true; }
            if (recording) recorded.Add(Time.unscaledDeltaTime * 1000f);
#endif
            float dt = Time.unscaledDeltaTime;
            window[wi] = dt; wi = (wi + 1) % window.Length; wn = Mathf.Min(wn + 1, window.Length);

            label.enabled = Visible;
            if (!Visible) return;
            refresh -= dt;
            if (refresh > 0f) return;
            refresh = 0.25f;
            float sum = 0f, worst = 0f;
            for (int i = 0; i < wn; i++) { sum += window[i]; worst = Mathf.Max(worst, window[i]); }
            float avg = wn > 0 ? sum / wn : 0f;
            int units = World.I != null ? World.I.units.Count : 0;
            label.text = Mathf.RoundToInt(avg > 0 ? 1f / avg : 0) + " fps   " + (avg * 1000f).ToString("0.0") + " ms avg   " + (worst * 1000f).ToString("0.0") + " ms worst\n" +
                         units + " units   " + QualityTier.Current + " quality";
        }

#if DEBUG
        // engine counters, sampled while recording (development builds report them; release builds read 0)
        static readonly (ProfilerCategory cat, string name, bool time)[] counterDefs =
        {
            (ProfilerCategory.Internal, "Main Thread", true),
            (ProfilerCategory.Scripts, "BehaviourUpdate", true),
            (ProfilerCategory.Scripts, "LateBehaviourUpdate", true),
            (ProfilerCategory.Animation, "Director.ProcessFrame", true),
            (ProfilerCategory.Render, "Batches Count", false),
            (ProfilerCategory.Render, "SetPass Calls Count", false),
            (ProfilerCategory.Render, "Triangles Count", false),
            (ProfilerCategory.Render, "Shadow Casters Count", false),
        };
        ProfilerRecorder[] counters;
        double[] counterSums;
        int counterFrames;

        void LateUpdate()
        {
            if (!recording || counters == null) return;
            for (int i = 0; i < counters.Length; i++) counterSums[i] += counters[i].LastValue;
            counterFrames++;
        }

        public void StartRecording()
        {
            recorded.Clear(); recording = true;
            counters = new ProfilerRecorder[counterDefs.Length];
            counterSums = new double[counterDefs.Length];
            counterFrames = 0;
            for (int i = 0; i < counterDefs.Length; i++) counters[i] = ProfilerRecorder.StartNew(counterDefs[i].cat, counterDefs[i].name);
        }

        /// <summary>Average of each engine counter over the recording: times in ms, counts as numbers.</summary>
        public string CounterSummary()
        {
            if (counters == null || counterFrames == 0) return "";
            var parts = new List<string>();
            for (int i = 0; i < counterDefs.Length; i++)
            {
                double avg = counterSums[i] / counterFrames;
                parts.Add(counterDefs[i].name + " " + (counterDefs[i].time ? (avg / 1e6).ToString("0.00") + " ms" : avg.ToString("0")));
                counters[i].Dispose();
            }
            counters = null;
            return string.Join(", ", parts);
        }

        /// <summary>Stops recording and returns a one-line summary: frames, average, median, 95th and 99th percentile, worst.</summary>
        public string StopRecording()
        {
            recording = false;
            if (recorded.Count == 0) return "no frames";
            var s = new List<float>(recorded);
            s.Sort();
            float avg = 0f; foreach (var v in s) avg += v; avg /= s.Count;
            float P(float q) => s[Mathf.Clamp(Mathf.RoundToInt(q * (s.Count - 1)), 0, s.Count - 1)];
            return s.Count + " frames, avg " + avg.ToString("0.00") + " ms (" + (1000f / avg).ToString("0") + " fps), median " + P(0.5f).ToString("0.00") +
                   ", p95 " + P(0.95f).ToString("0.00") + ", p99 " + P(0.99f).ToString("0.00") + ", worst " + s[s.Count - 1].ToString("0.00") + " ms";
        }
#endif
    }
}
