using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using EquipMonitor.Models;
using NModbus.IO;

namespace EquipMonitor.Comm;

/// <summary>TcpClient 를 NModbus IStreamResource 로 감싼다.</summary>
public sealed class TcpStreamResource : IStreamResource
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;

    public TcpStreamResource(TcpClient client)
    {
        _client = client;
        _stream = client.GetStream();
    }

    public int InfiniteTimeout => Timeout.Infinite;
    public int ReadTimeout { get => _stream.ReadTimeout; set => _stream.ReadTimeout = value; }
    public int WriteTimeout { get => _stream.WriteTimeout; set => _stream.WriteTimeout = value; }
    public void DiscardInBuffer() => _stream.Flush();
    public int Read(byte[] buffer, int offset, int count) => _stream.Read(buffer, offset, count);
    public void Write(byte[] buffer, int offset, int count) => _stream.Write(buffer, offset, count);
    public void Dispose() => _client.Dispose();
}

/// <summary>System.IO.Ports.SerialPort 를 NModbus IStreamResource 로 감싼다 (실제 RS-232/485).</summary>
public sealed class SerialStreamResource : IStreamResource
{
    private readonly SerialPort _port;
    public SerialStreamResource(SerialPort port) => _port = port;

    public int InfiniteTimeout => SerialPort.InfiniteTimeout;
    public int ReadTimeout { get => _port.ReadTimeout; set => _port.ReadTimeout = value; }
    public int WriteTimeout { get => _port.WriteTimeout; set => _port.WriteTimeout = value; }
    public void DiscardInBuffer() => _port.DiscardInBuffer();
    public int Read(byte[] buffer, int offset, int count) => _port.Read(buffer, offset, count);
    public void Write(byte[] buffer, int offset, int count) => _port.Write(buffer, offset, count);
    public void Dispose() => _port.Dispose();
}

/// <summary>
/// 송수신 바이트를 CommLogger 에 HEX 로 남기는 데코레이터.
/// 수신은 조각으로 들어오므로 버퍼에 모았다가 트랜잭션이 끝나면 FlushRx() 로 한 프레임으로 기록한다.
/// </summary>
public sealed class LoggingStreamResource : IStreamResource
{
    private readonly IStreamResource _inner;
    private readonly CommLogger _log;
    private readonly string _device;
    private readonly MemoryStream _rx = new();

    public LoggingStreamResource(IStreamResource inner, CommLogger log, string device)
    {
        _inner = inner;
        _log = log;
        _device = device;
    }

    public int InfiniteTimeout => _inner.InfiniteTimeout;
    public int ReadTimeout { get => _inner.ReadTimeout; set => _inner.ReadTimeout = value; }
    public int WriteTimeout { get => _inner.WriteTimeout; set => _inner.WriteTimeout = value; }
    public void DiscardInBuffer() => _inner.DiscardInBuffer();

    public int Read(byte[] buffer, int offset, int count)
    {
        int n = _inner.Read(buffer, offset, count);
        if (n > 0) lock (_rx) _rx.Write(buffer, offset, n);
        return n;
    }

    public void Write(byte[] buffer, int offset, int count)
    {
        FlushRx();
        _log.LogBytes(_device, CommDirection.TX, buffer.AsSpan(offset, count));
        _inner.Write(buffer, offset, count);
    }

    public void FlushRx()
    {
        lock (_rx)
        {
            if (_rx.Length == 0) return;
            _log.LogBytes(_device, CommDirection.RX, _rx.ToArray());
            _rx.SetLength(0);
        }
    }

    public void Dispose() => _inner.Dispose();
}

/// <summary>ASCII 시리얼 장비용 링크 추상화 (실제 포트 / 가상 장비)</summary>
public interface ISerialLink : IDisposable
{
    void Open();
    void Write(byte[] data);
    /// <summary>줄바꿈(LF)까지 읽는다. 타임아웃 시 TimeoutException.</summary>
    byte[] ReadLine(int timeoutMs);
}

public sealed class RealSerialLink : ISerialLink
{
    private readonly SerialPort _port;

    public RealSerialLink(DeviceConfig cfg)
    {
        _port = new SerialPort(cfg.PortName, cfg.BaudRate, cfg.Parity, cfg.DataBits, cfg.StopBits)
        {
            ReadTimeout = cfg.TimeoutMs,
            WriteTimeout = cfg.TimeoutMs
        };
    }

    public void Open() => _port.Open();
    public void Write(byte[] data) => _port.Write(data, 0, data.Length);

    public byte[] ReadLine(int timeoutMs)
    {
        _port.ReadTimeout = timeoutMs;
        var buf = new List<byte>();
        while (true)
        {
            int b = _port.ReadByte();
            if (b < 0) break;
            buf.Add((byte)b);
            if (b == 0x0A) break;
        }
        return buf.ToArray();
    }

    public void Dispose() => _port.Dispose();
}
