using System.Collections.Concurrent;
using System.Text;
using EquipMonitor.Models;

namespace EquipMonitor.Comm;

/// <summary>모든 드라이버가 공유하는 통신 로그 (스레드 안전 큐, UI 타이머가 꺼내 감)</summary>
public class CommLogger
{
    private readonly ConcurrentQueue<CommLogEntry> _queue = new();
    private long _txBytes, _rxBytes;

    public long TxBytes => Interlocked.Read(ref _txBytes);
    public long RxBytes => Interlocked.Read(ref _rxBytes);

    public void LogBytes(string device, CommDirection dir, ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return;
        if (dir == CommDirection.TX) Interlocked.Add(ref _txBytes, data.Length);
        else if (dir == CommDirection.RX) Interlocked.Add(ref _rxBytes, data.Length);
        Enqueue(new CommLogEntry(DateTime.Now, device, dir, ToHex(data), ToAscii(data), data.Length));
    }

    public void LogText(string device, CommDirection dir, string message)
        => Enqueue(new CommLogEntry(DateTime.Now, device, dir, "", message, 0));

    private void Enqueue(CommLogEntry e)
    {
        _queue.Enqueue(e);
        while (_queue.Count > 5000 && _queue.TryDequeue(out _)) { }
    }

    public List<CommLogEntry> Drain(int max = 1000)
    {
        var list = new List<CommLogEntry>();
        while (list.Count < max && _queue.TryDequeue(out var e)) list.Add(e);
        return list;
    }

    public static string ToHex(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(data.Length * 3);
        foreach (var b in data) sb.Append(b.ToString("X2")).Append(' ');
        return sb.ToString().TrimEnd();
    }

    public static string ToAscii(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(data.Length);
        foreach (var b in data)
        {
            sb.Append(b switch
            {
                0x0D => "<CR>",
                0x0A => "<LF>",
                >= 0x20 and < 0x7F => ((char)b).ToString(),
                _ => "."
            });
        }
        return sb.ToString();
    }
}
