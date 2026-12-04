using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Objective clip analysis used to pick SFX (instead of choosing by file name):
    /// duration, peak / RMS (dBFS), attack (time to 50 % of peak), tail (time from peak to -30 dB),
    /// brightness (zero-crossing rate, Hz) and brightness trend (2nd half vs 1st half → rising/falling contour).
    /// </summary>
    public static class PotionPalsAudioAnalysis
    {
        public struct Metrics
        {
            public string Path; public float Duration, PeakDb, RmsDb, AttackMs, TailMs, Brightness, Trend;
            public override string ToString() =>
                $"{System.IO.Path.GetFileNameWithoutExtension(Path),-34} {Duration,5:0.00}s pk{PeakDb,6:0.0} rms{RmsDb,6:0.0} atk{AttackMs,5:0}ms tail{TailMs,5:0}ms zcr{Brightness,6:0}Hz trend{Trend,5:+0.00;-0.00}";
        }

        public static Metrics? Analyze(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null || clip.loadType == AudioClipLoadType.Streaming) return null;
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return null;
            int ch = clip.channels, n = clip.samples, sr = clip.frequency;
            var mono = new float[n];
            for (int i = 0; i < n; i++) { float s = 0; for (int c = 0; c < ch; c++) s += data[i * ch + c]; mono[i] = s / ch; }

            float peak = 0; int peakAt = 0; double sum = 0;
            for (int i = 0; i < n; i++) { float a = Mathf.Abs(mono[i]); sum += a * a; if (a > peak) { peak = a; peakAt = i; } }
            float rms = Mathf.Sqrt((float)(sum / Mathf.Max(1, n)));
            int attack = 0; while (attack < n && Mathf.Abs(mono[attack]) < peak * 0.5f) attack++;
            // tail: last sample above -30 dB of peak
            int tail = n - 1; float floor = peak * 0.0316f; while (tail > peakAt && Mathf.Abs(mono[tail]) < floor) tail--;

            float Zcr(int from, int to)
            {
                int z = 0; for (int i = from + 1; i < to; i++) if ((mono[i - 1] >= 0) != (mono[i] >= 0)) z++;
                return to - from > 1 ? z * sr / 2f / (to - from) : 0f;
            }
            float b1 = Zcr(0, n / 2), b2 = Zcr(n / 2, n);
            return new Metrics
            {
                Path = path, Duration = clip.length,
                PeakDb = 20f * Mathf.Log10(Mathf.Max(peak, 1e-6f)), RmsDb = 20f * Mathf.Log10(Mathf.Max(rms, 1e-6f)),
                AttackMs = attack * 1000f / sr, TailMs = (tail - peakAt) * 1000f / sr,
                Brightness = Zcr(0, n), Trend = b1 > 0 ? (b2 - b1) / b1 : 0f,
            };
        }

        public static string Report(IEnumerable<string> paths)
        {
            var sb = new StringBuilder();
            foreach (var p in paths)
            {
                var m = Analyze(p);
                sb.AppendLine(m.HasValue ? m.Value.ToString() : "n/a  " + p);
            }
            return sb.ToString();
        }

        public static IEnumerable<string> Folder(string folder, string ext = "*.ogg") =>
            Directory.GetFiles(folder, ext).Select(f => f.Replace('\\', '/')).OrderBy(f => f);
    }
}
