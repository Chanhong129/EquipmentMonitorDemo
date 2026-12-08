using System.Diagnostics;

namespace EquipMonitor.Simulation;

/// <summary>
/// 가상 공정 모델. 시간에 따라 자연스럽게 변하는 값(주기 변동 + 노이즈)과
/// 가끔 발생하는 이상 이벤트(온도 상승, 유량 저하 등)를 만들어 알람을 유발한다.
/// </summary>
public sealed class ProcessSimulator
{
    private sealed class Channel
    {
        public required double Base;
        public required double Amp;
        public required double Period;
        public required double Noise;
        public required double EventAmp;
        public double EventDuration = 14;
        public double NextEventAt;
        public double EventStart = double.NegativeInfinity;
    }

    public static ProcessSimulator Shared { get; } = new();

    private readonly object _lock = new();
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private readonly Random _rng = new();
    private readonly Dictionary<string, Channel> _ch;

    public ProcessSimulator()
    {
        _ch = new()
        {
            ["Temp"] = new() { Base = 64, Amp = 7, Period = 120, Noise = 0.3, EventAmp = 24 },
            ["Pressure"] = new() { Base = 5.2, Amp = 0.6, Period = 40, Noise = 0.05, EventAmp = 2.9 },
            ["Flow"] = new() { Base = 48, Amp = 4, Period = 75, Noise = 0.5, EventAmp = -31 },
            ["Rpm"] = new() { Base = 1480, Amp = 45, Period = 30, Noise = 6, EventAmp = 330 },
            ["Vibration"] = new() { Base = 2.8, Amp = 0.6, Period = 22, Noise = 0.15, EventAmp = 5.5 },
            ["CoolTemp"] = new() { Base = 18, Amp = 1.5, Period = 90, Noise = 0.1, EventAmp = 9.5 },
            ["CoolFlow"] = new() { Base = 42, Amp = 3, Period = 60, Noise = 0.4, EventAmp = -18 },
            ["Current"] = new() { Base = 12, Amp = 1.8, Period = 35, Noise = 0.2, EventAmp = 8 },
        };
        foreach (var c in _ch.Values) c.NextEventAt = 25 + _rng.NextDouble() * 120;
    }

    public double Elapsed => _sw.Elapsed.TotalSeconds;

    /// <summary>데모/캡처용: 지정한 채널 이벤트를 n초 후에 발생하도록 예약</summary>
    public void ScheduleEvent(string channel, double inSeconds)
    {
        lock (_lock) _ch[channel].NextEventAt = Elapsed + inSeconds;
    }

    public double Get(string channel)
    {
        lock (_lock)
        {
            double t = Elapsed;
            var c = _ch[channel];
            if (t >= c.NextEventAt)
            {
                c.EventStart = t;
                c.NextEventAt = t + c.EventDuration + 60 + _rng.NextDouble() * 180;
            }
            double v = c.Base + c.Amp * Math.Sin(2 * Math.PI * t / c.Period) + Gauss() * c.Noise;
            double p = (t - c.EventStart) / c.EventDuration;
            if (p is >= 0 and <= 1) v += c.EventAmp * Math.Sin(Math.PI * p);
            return v;
        }
    }

    public bool IsEventActive(string channel)
    {
        lock (_lock)
        {
            var c = _ch[channel];
            double p = (Elapsed - c.EventStart) / c.EventDuration;
            return p is >= 0.25 and <= 0.75;
        }
    }

    /// <summary>계량기: 0 → 1000kg 충전, 유지, 배출을 반복. 가끔 과충전.</summary>
    public (double Weight, bool Stable) GetWeight()
    {
        lock (_lock)
        {
            double t = Elapsed % 60;
            int cycle = (int)(Elapsed / 60);
            double target = cycle % 4 == 2 ? 1068 : 1000;
            double w; bool stable;
            if (t < 40) { w = target * (t / 40); stable = false; }
            else if (t < 52) { w = target; stable = true; }
            else { w = target * (1 - (t - 52) / 8); stable = false; }
            return (Math.Max(0, w + Gauss() * 0.15), stable);
        }
    }

    /// <summary>PLC Holding Register 0~5 (Modbus TCP 슬레이브에 기록됨)</summary>
    public ushort[] GetPlcRegisters()
    {
        bool fault = IsEventActive("Temp") || IsEventActive("Pressure");
        bool door = Elapsed % 150 is > 100 and < 108;
        ushort status = (ushort)(1 | (fault ? 2 : 0) | (door ? 4 : 0));
        return
        [
            Reg(Get("Temp") * 10),
            Reg(Get("Pressure") * 100),
            Reg(Get("Flow") * 10),
            Reg(Get("Rpm")),
            Reg(Get("Vibration") * 100),
            status
        ];
    }

    /// <summary>인버터 Holding Register 0~1 (가상 Modbus RTU 슬레이브)</summary>
    public ushort[] GetInverterRegisters() =>
    [
        Reg(Get("Rpm") / 30.0 * 100),
        Reg(Get("Current") * 10)
    ];

    private static ushort Reg(double v) => (ushort)Math.Clamp(Math.Round(v), 0, 65535);

    private double Gauss()
    {
        double u1 = 1.0 - _rng.NextDouble(), u2 = _rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    }
}
