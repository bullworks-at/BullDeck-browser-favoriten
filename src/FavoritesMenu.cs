using System.Runtime.InteropServices;

namespace BrowserFavoriten;

/// <summary>
/// Favoriten als aufklappbares Windows-Menü an der Mausposition – wie das Favoriten-Menü von Edge: Ordner klappen
/// als Untermenü auf, jeder Eintrag mit Webseiten-Icon. Gibt die gewählte Adresse zurück (null = abgebrochen).
/// Läuft auf einem eigenen STA-Thread mit unsichtbarem Fenster; dunkel, wenn Windows dunkel eingestellt ist.
/// Die Einträge zeichnet das Plugin selbst (Owner-Draw), damit Zeilenhöhe, Schrift und Icons wie im Browser sind:
/// Zeile 32 px, Segoe UI 14 px, Icon 16 px, 12 px Abstand (bei 100 % Skalierung, wächst mit der Bildschirm-DPI).
/// </summary>
public static class FavoritesMenu
{
    static int _open;   // nur ein Menü gleichzeitig

    // Maße wie im Edge-Favoritenmenü (bei 96 dpi)
    const int RowPx = 32, FontPx = 14, IconPx = 16, PadPx = 12, ArrowPx = 36, MaxTextPx = 330;

    sealed record Item(string Text, IntPtr Bitmap, bool Enabled);
    static readonly List<Item> Items = [];
    static IntPtr _font;
    static int _dpi = 96;
    static bool _dark;
    static uint? _bgSet, _fgSet;
    static readonly WndProc Proc = WindowProc;
    static bool _classDone;

    static int Px(int v) => v * _dpi / 96;

    /// <summary>„#RRGGBB“ → COLORREF (0x00BBGGRR), sonst null.</summary>
    public static uint? ColorRef(string? c)
    {
        if (c is not { Length: 7 } || c[0] != '#' || !uint.TryParse(c[1..], System.Globalization.NumberStyles.HexNumber, null, out var rgb)) return null;
        return ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
    }

    /// <summary>Farbe a zu einem Anteil t (0…1) in Richtung b mischen (COLORREF).</summary>
    static uint Mix(uint a, uint b, double t)
    {
        uint Ch(int sh) => (uint)Math.Round(((a >> sh) & 0xFF) * (1 - t) + ((b >> sh) & 0xFF) * t) << sh;
        return Ch(0) | Ch(8) | Ch(16);
    }

    /// <param name="background">Hintergrundfarbe „#RRGGBB“ (null = wie Windows hell/dunkel)</param>
    /// <param name="foreground">Schriftfarbe „#RRGGBB“ (null = wie Windows hell/dunkel)</param>
    public static string? Show(Node root, Func<string, byte[]?> favicon, string? background = null, string? foreground = null)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (Interlocked.Exchange(ref _open, 1) == 1) return null;
        string? result = null;
        var t = new Thread(() =>
        {
            try { _bgSet = ColorRef(background); _fgSet = ColorRef(foreground); result = ShowOnThisThread(root, favicon); }
            catch (Exception e) { Log.Error("Favoriten-Menü: " + e.Message); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Interlocked.Exchange(ref _open, 0);
        return result;
    }

    /// <summary>Titel wie im Browser kürzen (Menüs werden sonst sehr breit); „&amp;“ wäre sonst ein Tastenkürzel.</summary>
    public static string MenuText(string title)
    {
        title = title.Replace('\t', ' ').Replace('\n', ' ').Trim();
        if (title.Length > 45) title = title[..44].TrimEnd() + "…";
        return title.Replace("&", "&&");
    }

    /// <summary>Text für die selbst gezeichneten Einträge: wie <see cref="MenuText"/>, aber ohne „&amp;“-Verdopplung.</summary>
    static string Title(string t) => MenuText(t).Replace("&&", "&");

    static bool IsDarkMode()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ Selbst gezeichnete Einträge

    static IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        if (msg == 0x002C /* WM_MEASUREITEM */)
        {
            var mi = Marshal.PtrToStructure<MEASUREITEMSTRUCT>(l);
            if (mi.CtlType == 1 /* ODT_MENU */ && (int)mi.itemData is var idx && idx >= 0 && idx < Items.Count)
            {
                var dc = GetDC(h);
                var old = SelectObject(dc, _font);
                GetTextExtentPoint32W(dc, Items[idx].Text, Items[idx].Text.Length, out var sz);
                SelectObject(dc, old);
                ReleaseDC(h, dc);
                mi.itemWidth = (uint)(Px(PadPx) + Px(IconPx) + Px(PadPx) + Math.Min(sz.cx, Px(MaxTextPx)) + Px(ArrowPx));
                mi.itemHeight = (uint)Px(RowPx);
                Marshal.StructureToPtr(mi, l, false);
                return (IntPtr)1;
            }
        }
        else if (msg == 0x002B /* WM_DRAWITEM */)
        {
            var di = Marshal.PtrToStructure<DRAWITEMSTRUCT>(l);
            if (di.CtlType == 1 && (int)di.itemData is var idx && idx >= 0 && idx < Items.Count)
            {
                DrawItem(di, Items[idx]);
                return (IntPtr)1;
            }
        }
        return DefWindowProcW(h, msg, w, l);
    }

    static void DrawItem(DRAWITEMSTRUCT di, Item it)
    {
        var r = di.rcItem;
        bool hot = (di.itemState & 0x1 /* ODS_SELECTED */) != 0 && it.Enabled;
        // COLORREF = 0x00BBGGRR. Eigene Farben aus den Einstellungen, sonst wie Windows hell/dunkel
        uint bg = _bgSet ?? (_dark ? 0x2C2C2Cu : 0xF9F9F9u);
        uint text = _fgSet ?? (_dark ? 0xFFFFFFu : 0x1A1A1Au);
        uint hi = Mix(bg, text, 0.12);                  // Markierung: Hintergrund leicht zur Schrift hin
        uint fg = it.Enabled ? text : Mix(bg, text, 0.5);
        var bgBrush = CreateSolidBrush(bg);
        FillRect(di.hDC, ref r, bgBrush);
        DeleteObject(bgBrush);
        if (hot)
        {
            // Markierung mit runden Ecken wie im Browser
            var b = CreateSolidBrush(hi);
            var oldB = SelectObject(di.hDC, b);
            var oldP = SelectObject(di.hDC, GetStockObject(8 /* NULL_PEN */));
            int inset = Px(4), rad = Px(8);
            RoundRect(di.hDC, r.left + inset, r.top + Px(1), r.right - inset + 1, r.bottom - Px(1) + 1, rad, rad);
            SelectObject(di.hDC, oldP); SelectObject(di.hDC, oldB);
            DeleteObject(b);
        }
        int x = r.left + Px(PadPx), size = Px(IconPx);
        if (it.Bitmap != IntPtr.Zero)
        {
            var mem = CreateCompatibleDC(di.hDC);
            var old = SelectObject(mem, it.Bitmap);
            AlphaBlend(di.hDC, x, r.top + (r.bottom - r.top - size) / 2, size, size, mem, 0, 0, size, size, 0x01FF0000 /* AC_SRC_OVER, 255, AC_SRC_ALPHA */);
            SelectObject(mem, old);
            DeleteDC(mem);
        }
        var tr = new RECT { left = x + size + Px(PadPx), top = r.top, right = r.right - Px(ArrowPx), bottom = r.bottom };
        var oldF = SelectObject(di.hDC, _font);
        SetBkMode(di.hDC, 1 /* TRANSPARENT */);
        SetTextColor(di.hDC, fg);
        DrawTextW(di.hDC, it.Text, it.Text.Length, ref tr, 0x20 /* SINGLELINE */ | 0x4 /* VCENTER */ | 0x8000 /* END_ELLIPSIS */ | 0x800 /* NOPREFIX */);
        SelectObject(di.hDC, oldF);
    }

    static string? ShowOnThisThread(Node root, Func<string, byte[]?> favicon)
    {
        try { SetThreadDpiAwarenessContext(-4); } catch { }
        try { SetPreferredAppMode(1); FlushMenuThemes(); } catch { }   // dunkle Menüs, wenn Windows dunkel ist
        GdiplusStartup(out var token, new GdiplusStartupInput { Version = 1 }, IntPtr.Zero);
        if (!_classDone)
        {
            var wc = new WNDCLASSEXW { cbSize = Marshal.SizeOf<WNDCLASSEXW>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc), lpszClassName = "BullDeckFavoritenMenu" };
            RegisterClassExW(ref wc);
            _classDone = true;
        }
        var hwnd = CreateWindowExW(0x80 /* WS_EX_TOOLWINDOW */, "BullDeckFavoritenMenu", "BullDeck Favoriten", 0x80000000 /* WS_POPUP */, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Items.Clear();
        var bitmaps = new List<IntPtr>();
        var urls = new List<string>();
        IntPtr menu = IntPtr.Zero, menuBrush = IntPtr.Zero;
        var prevFg = GetForegroundWindow();
        try
        {
            GetCursorPos(out var cur);
            _dpi = 96;
            try { if (GetDpiForMonitor(MonitorFromPoint(cur, 2), 0, out var dx, out _) == 0 && dx > 0) _dpi = (int)dx; } catch { }
            _dark = IsDarkMode();
            _font = CreateFontW(-Px(FontPx), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5 /* CLEARTYPE */, 0, "Segoe UI");
            int size = Px(IconPx);
            var folderBmp = MakeBitmap(size, g => DrawFolder(g, size)); bitmaps.Add(folderBmp);
            var pageBmp = MakeBitmap(size, g => DrawGlobe(g, size)); bitmaps.Add(pageBmp);

            IntPtr Build(Node folder)
            {
                var m = CreatePopupMenu();
                int pos = 0;
                foreach (var c in folder.Children)
                {
                    pos++;
                    if (c.IsFolder)
                    {
                        // Index merken, bevor Build() die Einträge des Unterordners anhängt
                        Items.Add(new Item(Title(c.Title), folderBmp, true));
                        var idx = Items.Count - 1;
                        var sub = Build(c);
                        AppendMenuW(m, 0x100 /* MF_OWNERDRAW */ | 0x10 /* MF_POPUP */, sub, (IntPtr)idx);
                    }
                    else
                    {
                        urls.Add(c.Url!);
                        var bmp = pageBmp;
                        if (favicon(c.Url!) is { } data && LoadImage(data) is { } img)
                        {
                            var fb = MakeBitmap(size, g => GdipDrawImageRectI(g, img, 0, 0, size, size));
                            GdipDisposeImage(img);
                            if (fb != IntPtr.Zero) { bitmaps.Add(fb); bmp = fb; }
                        }
                        Items.Add(new Item(Title(c.Title.Length > 0 ? c.Title : c.Url!), bmp, true));
                        AppendMenuW(m, 0x100 /* MF_OWNERDRAW */, (IntPtr)urls.Count, (IntPtr)(Items.Count - 1));
                    }
                }
                if (pos == 0)
                {
                    Items.Add(new Item("(leer)", IntPtr.Zero, false));
                    AppendMenuW(m, 0x100 | 0x3 /* MF_GRAYED | MF_DISABLED */, IntPtr.Zero, (IntPtr)(Items.Count - 1));
                }
                return m;
            }
            menu = Build(root);
            if (_bgSet is { } bgc)
            {
                // Eigene Hintergrundfarbe auch für die Ränder des Menüs und aller Untermenüs
                menuBrush = CreateSolidBrush(bgc);
                var mi = new MENUINFO { cbSize = Marshal.SizeOf<MENUINFO>(), fMask = 0x2 /* MIM_BACKGROUND */ | 0x80000000 /* MIM_APPLYTOSUBMENUS */, hbrBack = menuBrush };
                SetMenuInfo(menu, ref mi);
            }

            // Damit das Menü sich beim Klick daneben schließt, muss unser Fenster vorne sein
            uint fgThread = GetWindowThreadProcessId(prevFg, out _), me = GetCurrentThreadId();
            if (fgThread != 0 && fgThread != me) AttachThreadInput(me, fgThread, true);
            SetForegroundWindow(hwnd);
            if (fgThread != 0 && fgThread != me) AttachThreadInput(me, fgThread, false);

            int cmd = TrackPopupMenuEx(menu, 0x0100 /* TPM_RETURNCMD */ | 0x0002 /* TPM_RIGHTBUTTON */, cur.X, cur.Y, hwnd, IntPtr.Zero);
            PostMessageW(hwnd, 0, IntPtr.Zero, IntPtr.Zero);   // WM_NULL – Menü sauber beenden
            if (cmd > 0 && cmd <= urls.Count) return urls[cmd - 1];
            if (prevFg != IntPtr.Zero) SetForegroundWindow(prevFg);   // abgebrochen: Fokus zurück
            return null;
        }
        finally
        {
            if (menu != IntPtr.Zero) DestroyMenu(menu);
            foreach (var b in bitmaps) DeleteObject(b);
            if (_font != IntPtr.Zero) { DeleteObject(_font); _font = IntPtr.Zero; }
            if (menuBrush != IntPtr.Zero) DeleteObject(menuBrush);
            Items.Clear();
            DestroyWindow(hwnd);
            GdiplusShutdown(token);
        }
    }

    // ------------------------------------------------------------------ Bilder (32-Bit-DIB mit vormultipliziertem Alpha, wie Menüs es brauchen)

    static IntPtr? LoadImage(byte[] data)
    {
        var stream = SHCreateMemStream(data, (uint)data.Length);
        if (stream == IntPtr.Zero) return null;
        try { return GdipCreateBitmapFromStream(stream, out var img) == 0 && img != IntPtr.Zero ? img : null; }
        finally { Marshal.Release(stream); }
    }

    /// <summary>Mit GDI+ in ein PARGB-Bild zeichnen und daraus eine DIB-Section machen.</summary>
    static IntPtr MakeBitmap(int size, Action<IntPtr> draw)
    {
        const int PARGB = 0xE200B;
        if (GdipCreateBitmapFromScan0(size, size, 0, PARGB, IntPtr.Zero, out var bmp) != 0) return IntPtr.Zero;
        try
        {
            GdipGetImageGraphicsContext(bmp, out var g);
            GdipSetSmoothingMode(g, 4 /* AntiAlias */);
            GdipSetInterpolationMode(g, 7 /* HighQualityBicubic */);
            GdipSetPixelOffsetMode(g, 4 /* Half */);
            draw(g);
            GdipDeleteGraphics(g);

            var rect = new GpRect { Width = size, Height = size };
            var bd = new BitmapData();
            if (GdipBitmapLockBits(bmp, ref rect, 1 /* ReadOnly */, PARGB, ref bd) != 0) return IntPtr.Zero;
            try
            {
                var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
                var dib = CreateDIBSection(IntPtr.Zero, ref bi, 0, out var bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) return IntPtr.Zero;
                var row = new byte[size * 4];
                for (int y = 0; y < size; y++)
                {
                    Marshal.Copy(bd.Scan0 + y * bd.Stride, row, 0, row.Length);
                    Marshal.Copy(row, 0, bits + y * size * 4, row.Length);
                }
                return dib;
            }
            finally { GdipBitmapUnlockBits(bmp, ref bd); }
        }
        finally { GdipDisposeImage(bmp); }
    }

    static void DrawFolder(IntPtr g, int s)
    {
        GdipCreateSolidFill(0xFFE8B84A, out var tab);
        GdipCreateSolidFill(0xFFF5C542, out var body);
        GdipFillRectangle(g, tab, s * 0.06f, s * 0.18f, s * 0.40f, s * 0.20f);
        GdipFillRectangle(g, body, s * 0.06f, s * 0.30f, s * 0.88f, s * 0.54f);
        GdipDeleteBrush(tab); GdipDeleteBrush(body);
    }

    static void DrawGlobe(IntPtr g, int s)
    {
        GdipCreatePen1(0xFF8AB4F8, Math.Max(1f, s / 12f), 2, out var pen);
        float m = s * 0.12f, d = s - 2 * m;
        GdipDrawEllipse(g, pen, m, m, d, d);
        GdipDrawLine(g, pen, m, s / 2f, s - m, s / 2f);
        GdipDrawEllipse(g, pen, s * 0.34f, m, s * 0.32f, d);
        GdipDeletePen(pen);
    }

    // ------------------------------------------------------------------ Win32 / GDI+

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] struct MEASUREITEMSTRUCT { public uint CtlType, CtlID, itemID, itemWidth, itemHeight; public IntPtr itemData; }
    [StructLayout(LayoutKind.Sequential)] struct DRAWITEMSTRUCT { public uint CtlType, CtlID, itemID, itemAction, itemState; public IntPtr hwndItem, hDC; public RECT rcItem; public IntPtr itemData; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEXW
    {
        public int cbSize; public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; public IntPtr hIconSm;
    }
    [StructLayout(LayoutKind.Sequential)] struct MENUINFO { public int cbSize; public uint fMask, dwStyle, cyMax; public IntPtr hbrBack; public uint dwContextHelpID; public IntPtr dwMenuData; }
    [DllImport("user32.dll")] static extern bool SetMenuInfo(IntPtr m, ref MENUINFO mi);
    delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref WNDCLASSEXW wc);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")] static extern bool AppendMenuW(IntPtr m, uint flags, IntPtr id, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref RECT r, IntPtr brush);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int DrawTextW(IntPtr dc, string text, int len, ref RECT r, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dx, out uint dy);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int i);
    [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] static extern bool RoundRect(IntPtr dc, int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextExtentPoint32W(IntPtr dc, string s, int len, out SIZE size);
    [DllImport("msimg32.dll")] static extern bool AlphaBlend(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint blend);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MENUITEMINFOW
    {
        public int cbSize; public uint fMask, fType, fState, wID; public IntPtr hSubMenu, hbmpChecked, hbmpUnchecked, dwItemData;
        public IntPtr dwTypeData; public uint cch; public IntPtr hbmpItem;
    }
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    [StructLayout(LayoutKind.Sequential)] struct GpRect { public int X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapData { public int Width, Height, Stride, PixelFormat; public IntPtr Scan0, Reserved; }
    [StructLayout(LayoutKind.Sequential)] struct GdiplusStartupInput { public int Version; public IntPtr Callback; public int SuppressBackgroundThread, SuppressExternalCodecs; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(IntPtr m, uint flags, IntPtr id, string text);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetMenuItemInfoW(IntPtr m, uint item, bool byPos, ref MENUITEMINFOW mii);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr m, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    static void SetThreadDpiAwarenessContext(int ctx) => SetThreadDpiAwarenessContext((IntPtr)ctx);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("shlwapi.dll")] static extern IntPtr SHCreateMemStream(byte[] data, uint size);

    [DllImport("gdiplus.dll")] static extern int GdiplusStartup(out IntPtr token, GdiplusStartupInput input, IntPtr output);
    [DllImport("gdiplus.dll")] static extern void GdiplusShutdown(IntPtr token);
    [DllImport("gdiplus.dll")] static extern int GdipCreateBitmapFromStream(IntPtr stream, out IntPtr bmp);
    [DllImport("gdiplus.dll")] static extern int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, IntPtr scan0, out IntPtr bmp);
    [DllImport("gdiplus.dll")] static extern int GdipGetImageGraphicsContext(IntPtr img, out IntPtr g);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteGraphics(IntPtr g);
    [DllImport("gdiplus.dll")] static extern int GdipDisposeImage(IntPtr img);
    [DllImport("gdiplus.dll")] static extern int GdipSetSmoothingMode(IntPtr g, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipSetInterpolationMode(IntPtr g, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipSetPixelOffsetMode(IntPtr g, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipDrawImageRectI(IntPtr g, IntPtr img, int x, int y, int w, int h);
    [DllImport("gdiplus.dll")] static extern int GdipBitmapLockBits(IntPtr bmp, ref GpRect rect, int flags, int format, ref BitmapData data);
    [DllImport("gdiplus.dll")] static extern int GdipBitmapUnlockBits(IntPtr bmp, ref BitmapData data);
    [DllImport("gdiplus.dll")] static extern int GdipCreateSolidFill(uint argb, out IntPtr brush);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteBrush(IntPtr brush);
    [DllImport("gdiplus.dll")] static extern int GdipFillRectangle(IntPtr g, IntPtr brush, float x, float y, float w, float h);
    [DllImport("gdiplus.dll")] static extern int GdipCreatePen1(uint argb, float width, int unit, out IntPtr pen);
    [DllImport("gdiplus.dll")] static extern int GdipDeletePen(IntPtr pen);
    [DllImport("gdiplus.dll")] static extern int GdipDrawEllipse(IntPtr g, IntPtr pen, float x, float y, float w, float h);
    [DllImport("gdiplus.dll")] static extern int GdipDrawLine(IntPtr g, IntPtr pen, float x1, float y1, float x2, float y2);
}
