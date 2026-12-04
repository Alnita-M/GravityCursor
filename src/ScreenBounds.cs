namespace GravityCursor;

/// <summary>多显示器工作区查询。地板随光标所在屏幕切换，并在显示设置变化时失效。</summary>
public static class ScreenBounds
{
    private static Rectangle _cachedBounds = Rectangle.Empty;
    private static int _cachedWorkBottom;
    private static int _cachedScreenBottom;

    public static Rectangle Virtual => SystemInformation.VirtualScreen;

    /// <summary>
    /// 返回 (x, y) 所在显示器的地板。
    /// offset = 0 落在工作区底（任务栏之上）；负值向下（可越过任务栏），
    /// 但永远不越过该显示器的物理底边。
    /// </summary>
    public static int FloorAt(int x, int y, int offset)
    {
        EnsureCache(x, y);

        int floor = _cachedWorkBottom - offset;
        if (floor > _cachedScreenBottom) floor = _cachedScreenBottom;
        if (floor < _cachedBounds.Top) floor = _cachedBounds.Top;

        return floor;
    }

    private static void EnsureCache(int x, int y)
    {
        if (!_cachedBounds.IsEmpty
            && x >= _cachedBounds.Left && x < _cachedBounds.Right
            && y >= _cachedBounds.Top && y <= _cachedBounds.Bottom)
        {
            return;
        }

        var screen = Screen.FromPoint(new Point(x, y));
        _cachedBounds = screen.Bounds;
        _cachedWorkBottom = screen.WorkingArea.Bottom - 1;
        _cachedScreenBottom = screen.Bounds.Bottom - 1;
    }

    /// <summary>显示设置变化（分辨率、任务栏、显示器布局）后必须调用。</summary>
    public static void Invalidate() => _cachedBounds = Rectangle.Empty;
}
