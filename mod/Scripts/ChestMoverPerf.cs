using System.Text;
using UnityEngine;

// Cost of the mod's per-frame work, written to Player.log every few seconds while "Debug log" is on. Off = no
// measuring at all (Begin returns at once). Time comes from UnityEngine.Time.realtimeSinceStartupAsDouble: the mod
// loader refuses Stopwatch.
//
// Line format:
//   [ChestMover] Perf 10s: 600 frames | update avg 0.012 ms max 0.40 ms | outline avg ... | gc0 +0
// avg and max are per call, in milliseconds; "calls" is how many times that part ran in the window. A frame at 60 FPS
// has 16.7 ms: anything under ~0.1 ms average is not worth worrying about.
public static class ChestMoverPerf
{
    public enum Section
    {
        Update,
        Tick,
        Candidate,
        Markers,
        Outline,
    }

    private const double ReportInterval = 10.0;
    // A single call slower than this is logged on its own, with what ran.
    private const double SlowCallMs = 2.0;
    private static readonly string[] Names = { "update", "tick", "candidate", "markers", "outline" };

    private static readonly int[] _count = new int[5];
    private static readonly double[] _total = new double[5];
    private static readonly double[] _max = new double[5];
    private static double _windowStart = -1;
    private static int _frames;
    private static int _gcStart;
    private static readonly StringBuilder _sb = new StringBuilder();

    public static double Begin()
    {
        return ChestMoverConfig.DebugLogging ? Time.realtimeSinceStartupAsDouble : 0.0;
    }

    public static void End(Section section, double start)
    {
        if (start <= 0.0)
        {
            return;
        }
        double ms = (Time.realtimeSinceStartupAsDouble - start) * 1000.0;
        int i = (int)section;
        _count[i]++;
        _total[i] += ms;
        if (ms > _max[i])
        {
            _max[i] = ms;
        }
        if (ms >= SlowCallMs)
        {
            Debug.Log($"[{ChestMoverMod.MOD_NAME}] Perf: slow {Names[i]} call, {ms:0.00} ms");
        }
    }

    // Called once per frame, at the end of the mod's Update.
    public static void Report()
    {
        if (!ChestMoverConfig.DebugLogging)
        {
            _windowStart = -1;
            return;
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (_windowStart < 0)
        {
            Restart(now);
            return;
        }
        _frames++;
        if (now - _windowStart < ReportInterval)
        {
            return;
        }
        _sb.Clear();
        _sb.Append("Perf ").Append(((int)(now - _windowStart)).ToString()).Append("s: ").Append(_frames).Append(" frames");
        for (int i = 0; i < Names.Length; i++)
        {
            if (_count[i] == 0)
            {
                continue;
            }
            _sb.Append(" | ").Append(Names[i]).Append(" avg ").Append((_total[i] / _count[i]).ToString("0.000"))
                .Append(" ms max ").Append(_max[i].ToString("0.00")).Append(" ms (").Append(_count[i]).Append(" calls)");
        }
        _sb.Append(" | gc0 +").Append(System.GC.CollectionCount(0) - _gcStart);
        Debug.Log($"[{ChestMoverMod.MOD_NAME}] {_sb}");
        Restart(now);
    }

    private static void Restart(double now)
    {
        _windowStart = now;
        _frames = 0;
        _gcStart = System.GC.CollectionCount(0);
        for (int i = 0; i < _count.Length; i++)
        {
            _count[i] = 0;
            _total[i] = 0;
            _max[i] = 0;
        }
    }
}
