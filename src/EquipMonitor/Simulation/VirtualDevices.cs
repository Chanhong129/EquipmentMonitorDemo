using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using EquipMonitor.Comm;
using NModbus.IO;

namespace EquipMonitor.Simulation;

/// <summary>
/// 가상 RS-485 계근 인디케이터. "W?" 요청을 받으면 "ST,GS,+0123.45kg" 형식으로 응답한다.
/// 실제 시리얼 포트 없이 SerialAsciiDriver 경로를 그대로 테스트할 수 있다.
/// </summary>
public sealed class VirtualScaleLink : ISerialLink
{
    private readonly ProcessSimulator _sim;
    private readonly BlockingCollection<byte[]> _responses = new();

    public VirtualScaleLink(ProcessSimulator sim) => _sim = sim;

    public void Open() { }

    public void Write(byte[] data)
    {
        var cmd = Encoding.ASCII.GetString(data).Trim();
        if (cmd.StartsWith("W", StringComparison.OrdinalIgnoreCase))
        {
            var (w, stable) = _sim.GetWeight();
            string head = w > 1150 ? "OL" : stable ? "ST" : "US";
            string line = $"{head},GS,{(w >= 0 ? "+" : "-")}{Math.Abs(w).ToString("0000.00", CultureInfo.InvariantCulture)}kg\r\n";
            Thread.Sleep(15); // 9600bps 전송 지연 흉내
            _responses.Add(Encoding.ASCII.GetBytes(line));
        }
    }

    public byte[] ReadLine(int timeoutMs)
    {
        if (_responses.TryTake(out var line, timeoutMs)) return line;
        throw new TimeoutException("가상 계량기 응답 없음");
    }

    public void Dispose() => _responses.Dispose();
}

/// <summary>
/// 가상 Modbus RTU 슬레이브(인버터). NModbus RTU 마스터가 보낸 실제 RTU 프레임(CRC 포함)을 해석해서
/// Function 03 (Read Holding Registers) 응답 프레임을 만들어 돌려준다.
/// </summary>
public sealed class VirtualRtuSlaveStream : IStreamResource
{
    private readonly ProcessSimulator _sim;
    private readonly byte _slaveId;
    private readonly object _lock = new();
    private readonly Queue<byte> _out = new();
    private readonly AutoResetEvent _dataReady = new(false);

    public VirtualRtuSlaveStream(ProcessSimulator sim, byte slaveId)
    {
        _sim = sim;
        _slaveId = slaveId;
    }

    public int InfiniteTimeout => Timeout.Infinite;
    public int ReadTimeout { get; set; } = 1000;
    public int WriteTimeout { get; set; } = 1000;

    public void DiscardInBuffer()
    {
        lock (_lock) _out.Clear();
    }

    public void Write(byte[] buffer, int offset, int count)
    {
        var req = buffer.AsSpan(offset, count).ToArray();
        if (req.Length < 8 || req[0] != _slaveId || !CrcOk(req)) return; // 다른 국번이거나 CRC 오류 → 무응답
        byte fc = req[1];
        int start = (req[2] << 8) | req[3];
        int qty = (req[4] << 8) | req[5];
        var regs = _sim.GetInverterRegisters();

        List<byte> resp;
        if (fc != 0x03)
        {
            resp = [_slaveId, (byte)(fc | 0x80), 0x01]; // Illegal function
        }
        else if (start + qty > regs.Length || qty == 0)
        {
            resp = [_slaveId, 0x83, 0x02]; // Illegal data address
        }
        else
        {
            resp = [_slaveId, 0x03, (byte)(qty * 2)];
            for (int i = 0; i < qty; i++)
            {
                resp.Add((byte)(regs[start + i] >> 8));
                resp.Add((byte)(regs[start + i] & 0xFF));
            }
        }
        ushort crc = Crc16(resp.ToArray(), resp.Count);
        resp.Add((byte)(crc & 0xFF));
        resp.Add((byte)(crc >> 8));
        Thread.Sleep(8); // 19200bps 전송 지연 흉내
        lock (_lock) foreach (var b in resp) _out.Enqueue(b);
        _dataReady.Set();
    }

    /// <summary>Modbus RTU CRC-16 (poly 0xA001, init 0xFFFF), 전송 순서는 Low → High</summary>
    public static ushort Crc16(byte[] data, int length)
    {
        ushort crc = 0xFFFF;
        for (int i = 0; i < length; i++)
        {
            crc ^= data[i];
            for (int b = 0; b < 8; b++)
                crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
        }
        return crc;
    }

    private static bool CrcOk(byte[] frame)
    {
        ushort crc = Crc16(frame, frame.Length - 2);
        return frame[^2] == (crc & 0xFF) && frame[^1] == (crc >> 8);
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(ReadTimeout);
        while (true)
        {
            lock (_lock)
            {
                if (_out.Count > 0)
                {
                    int n = 0;
                    while (n < count && _out.Count > 0) buffer[offset + n++] = _out.Dequeue();
                    return n;
                }
            }
            var remain = deadline - DateTime.UtcNow;
            if (remain <= TimeSpan.Zero) throw new TimeoutException("RTU 응답 타임아웃");
            _dataReady.WaitOne(remain);
        }
    }

    public void Dispose() => _dataReady.Dispose();
}
