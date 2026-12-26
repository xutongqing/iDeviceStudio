using Avalonia.VisualTree;
using iMobileDevice.Managed.Apps;

namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Installed[]? applications;
    private int appScope;
    private string searchTerm = "";
    private bool bySize;
    private CancellationTokenSource? iconLoad;
    private readonly Dictionary<string, Bitmap> iconCache = [];

    private void ClearIcons()
    {
        iconLoad?.Cancel();
        foreach (var icon in iconCache.Values) icon.Dispose();
        iconCache.Clear();
    }

    private static void SetIcon(Border tile, Bitmap icon)
    {
        tile.Background = Brushes.Transparent;
        tile.ClipToBounds = true;
        tile.Child = new Image { Source = icon };
    }

    // Icons are optional. Keep name tiles when SpringBoard isn't available.
    private async Task PopulateIcons(Target target, Dictionary<string, Border> tiles)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        iconLoad = cts;
        cts.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            await Task.Delay(180, cts.Token);
            await foreach (var (id, bytes) in Devices.IconsAsync(target, tiles.Keys, cts.Token))
            {
                if (cts.IsCancellationRequested) break;
                using var data = new MemoryStream(bytes);
                var icon = Bitmap.DecodeToWidth(data, 96);
                iconCache.Add(id, icon);
                SetIcon(tiles[id], icon);
            }
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine($"Icons unavailable: {e.GetType().Name}"); }
        finally { if (iconLoad == cts) iconLoad = null; }
    }

    private async Task LoadApps()
    {
        iconLoad?.Cancel();
        if (demo) applications = Examples.Apps;
        else if (phone != null)
            await Work("正在读取应用列表", async token => applications = await Devices.ApplicationsAsync(phone.Target, token), 90);
        ClearIcons();
        RenderPage();
    }

    private Control ApplicationsView()
    {
        var search = new TextBox { Watermark = "搜索名称或 Bundle ID", Text = searchTerm, FontSize = 14, Height = 42,
            InnerLeftContent = Glyph("search", Muted).Pad(10, 0), Background = Brush(Soft), BorderThickness = new(0) };
        var filters = Line(4);
        var install = Button("安装 IPA", "plus", Install, "primary");
        var list = Stack(0).Pad(0, 0, 12);
        var scroll = Scroll(list);
        var count = Text("", 13, Muted);
        var pager = new ContentControl();
        int index = 0;
        void Update()
        {
            iconLoad?.Cancel();
            list.Children.Clear();
            scroll.Offset = default;
            var data = (applications ?? []).Where(a => a.Matches(searchTerm, appScope));
            var filtered = (bySize ? data.OrderByDescending(a => a.Size) : data.OrderByDescending(a => a.User)
                .ThenBy(a => a.Name)).ToList();
            count.Text = $"共 {filtered.Count} 个应用";
            if (filtered.Count == 0)
                list.Children.Add(Text(applications == null ? "未读取到列表，请点击刷新重试" : "没有匹配的应用",
                    15, Muted).Place(Center).Pad(0, 64));
            pager.Content = Pager(filtered.Count, index, i => { index = i; Update(); });
            var tiles = new Dictionary<string, Border>();
            foreach (var app in filtered.Skip(index * PageLength).Take(PageLength))
            {
                if (list.Children.Count > 0) list.Children.Add(Divider());
                list.Children.Add(AppRow(app, tiles));
            }
            if (!demo && phone != null && tiles.Count != 0) _ = PopulateIcons(phone.Target, tiles);
        }
        search.TextChanged += (_, _) =>
        {
            if (search.Text == searchTerm || !search.IsAttachedToVisualTree()) return;
            searchTerm = search.Text ?? ""; index = 0; Update();
        };
        string[] tabs = ["全部", "用户", "系统"];
        for (int i = 0; i < tabs.Length; i++)
        {
            int scope = i;
            filters.Children.Add(Button(tabs[i], "", () => { appScope = scope; RenderPage(); }, appScope == i ? "active" : ""));
        }
        Update();
        var toolbar = Columns("*,Auto,Auto", search.Pad(0, 0, 14), filters.Pad(0, 0, 14), install);
        var head = Columns("*,96,112,74", Text("应用名称", 13, Muted), Text("版本", 13, Muted),
            Button(bySize ? "大小 ↓" : "大小", "", () => { bySize = !bySize; RenderPage(); }, "link").Pad(-14, 0), Text("操作", 13, Muted).Place(Right));
        return Card(Rows("Auto,Auto,Auto,*,Auto", toolbar, head.Pad(0, 16, 12, 4), Divider(), scroll, Columns("*,Auto", count, pager).Pad(0, 12)));
    }

    private Control AppRow(Installed app, Dictionary<string, Border> tiles)
    {
        string[] colors = ["#546AF6", "#2094D8", "#974BD6", "#0EAB8C", "#E67842", "#E45776"];
        var tile = Box(Text(System.Globalization.StringInfo.GetNextTextElement(app.Name.Length > 0 ? app.Name : "?").ToUpperInvariant(),
            19, White, true).Place(Center), colors[app.Id.Sum(c => (int)c) % colors.Length], 11);
        tile.Width = tile.Height = 40;
        if (iconCache.TryGetValue(app.Id, out var cached)) SetIcon(tile, cached);
        else tiles[app.Id] = tile;
        var id = Text(app.Id, 12, Muted);
        ToolTip.SetTip(id, app.Id);
        Control action = app.User ? Button("卸载", "", () => Uninstall(app), "soft").Place(Right)
            : Text("系统", 13, Muted).Place(Right);
        var row = Columns("*,96,112,74", Columns("Auto,*", tile, Stack(4, Text(app.Name, 15, bold: true), id)
            .Place(HorizontalAlignment.Stretch).Pad(13, 0, 10)), Text(app.Version, 13, Body), Text(Space.Size(app.Size), 13, Body), action);
        row.Height = 69;
        return row;
    }

    private async void Install()
    {
        if (demo || phone == null) { Toast("请连接真实设备后安装签名 IPA"); return; }
        var current = phone;
        try
        {
            var result = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "选择已签名的 IPA", AllowMultiple = false,
                FileTypeFilter = [new("iOS 应用") { Patterns = ["*.ipa"] }]
            });
            var file = result.FirstOrDefault()?.TryGetLocalPath();
            if (file == null || current != phone || demo || !file.EndsWith(".ipa", StringComparison.OrdinalIgnoreCase)) return;
            if (!await Confirm("安装应用", $"将 {Path.GetFileName(file)} 安装到 {current.Name}（{current.Target.Hint}）。仅使用可信的已签名安装包，已有版本可能会被替换。", "确认安装")) return;
            var progress = new Progress<AppOperationProgress>(p =>
            {
                if (jobText != null) jobText.Text = p.PercentComplete is int n ? $"安装进度  {n}%" : "正在传输与校验…";
            });
            if (await Work("正在安装应用", token => Devices.InstallAsync(current.Target, file, progress, token), 600))
            {
                Toast("安装完成"); await LoadApps();
            }
        }
        catch (Exception e) { Toast(Failure(e)); }
    }

    private async void Uninstall(Installed app)
    {
        if (demo || phone == null) { Toast("演示模式不会卸载应用"); return; }
        var current = phone;
        if (!app.User || !await Confirm("卸载 " + app.Name, $"将从 {current.Name}（{current.Target.Hint}）移除 {app.Id} 以及它在设备上的数据。此操作无法撤销。", "卸载", true)) return;
        if (await Work("正在卸载应用", token => Devices.UninstallAsync(current.Target, app, token), 120))
        {
            Toast("应用已卸载"); await LoadApps();
        }
    }
}
