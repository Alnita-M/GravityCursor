namespace GravityCursor;

/// <summary>
/// 一对坐标。读写都走同一把锁，保证 (X, Y) 是自洽快照，
/// 避免钩子线程读到「新 X + 旧 Y」的撕裂组合。
/// </summary>
public sealed class CoordPair
{
    private readonly object _gate = new();
    private int _x;
    private int _y;

    public (int X, int Y) Get()
    {
        lock (_gate) return (_x, _y);
    }

    public void Set(int x, int y)
    {
        lock (_gate)
        {
            _x = x;
            _y = y;
        }
    }

    public void Add(int dx, int dy)
    {
        lock (_gate)
        {
            _x += dx;
            _y += dy;
        }
    }
}
