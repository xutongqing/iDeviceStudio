using iMobileDevice.Managed.Apps;

namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Installed[]? applications;
    private int appScope, appIndex;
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
        appIndex = 0;
        ClearIcons();
        RenderPage();
    }

    private Control ApplicationsView()
    {
        var list = Stack(0).Pad(0, 0, 12);
        var scroll = Scroll(list);
        var count = Text("", 13, Muted);
        var pager = new ContentControl();

        void Update()
        {
            iconLoad?.Cancel();
            list.Children.Clear();
            scroll.Offset = default;
            var data = (applications ?? []).Where(a => a.Matches(searchTerm, appScope));
            var filtered = (bySize ? data.OrderByDescending(a => a.Size) : data.OrderByDescending(a => a.User)
                .ThenBy(a => a.Name)).ToList();
            appIndex = Math.Min(appIndex, Math.Max(0, (filtered.Count - 1) / PageLength));
            count.Text = $"共 {filtered.Count} 个应用";
            if (filtered.Count == 0)
                list.Children.Add(applications == null ? Empty("apps", "未读取到列表", "请检查连接后点击右上角的刷新按钮。")
                    : Empty("search", "没有匹配的应用", "试试其他名称、Bundle ID 或应用分类。"));
            pager.Content = Pager(filtered.Count, appIndex, i => { appIndex = i; Update(); });
            var tiles = new Dictionary<string, Border>();
            foreach (var app in filtered.Skip(appIndex * PageLength).Take(PageLength))
            {
                if (list.Children.Count > 0) list.Children.Add(Divider());
                list.Children.Add(AppRow(app, tiles));
            }
            if (!demo && phone != null && tiles.Count != 0) _ = PopulateIcons(phone.Target, tiles);
        }
        var search = Search("搜索名称或 Bundle ID", searchTerm, value =>
        {
            if (searchTerm == value) return;
            searchTerm = value; appIndex = 0; Update();
        });
        Button Tab(int scope, string label) => Button(label, "", () =>
        {
            appScope = scope; appIndex = 0; RenderPage();
        }, scope == appScope ? "selected" : "");
        var filters = Segments(Tab(0, "全部"), Tab(1, "用户"), Tab(2, "系统"));
        Update();
        var toolbar = Columns("*,Auto", search.Pad(0, 0, 16), filters);
        var sort = Button(bySize ? "大小 ↓" : "大小", bySize ? "" : "switch", () =>
        {
            bySize = !bySize; appIndex = 0; RenderPage();
        }, "link", bySize ? "按名称排序" : "按大小排序", 14);
        sort.Padding = new(0);
        var head = Columns(AppWidths, Text("应用名称", 13, Muted), Text("版本", 13, Muted),
            sort.Place(Left), Text("操作", 13, Muted).Place(Right));
        return Card(Rows("Auto,Auto,Auto,*,Auto,Auto", toolbar, head.Pad(0, Gap, 12, 4),
            Divider(), scroll, Divider(), Columns("*,Auto", count, pager).Pad(0, 12)));
    }

    private string AppWidths => Compact ? "*,92,105,68" : "*,132,144,76";

    private static string? SampleIcon(string id) => id switch
    {
        "com.example.orbit" => "Orbit", "com.example.ink" => "Ink", "com.example.wave" => "Wave",
        "com.example.focus" => "Clock", "com.example.luma" => "Luma", "com.example.travel" => "Travel",
        "com.apple.mobilesafari" => "Browser", "com.apple.Maps" => "Map", "com.apple.camera" => "Camera",
        _ => null
    };

    private Control AppRow(Installed app, Dictionary<string, Border> tiles)
    {
        string[] colors = ["#4260D4", "#176BB7", "#8D46CF", "#087D6D", "#BA4E1F", "#C22D5D"];
        var tile = Box(Text(System.Globalization.StringInfo.GetNextTextElement(app.Name.Length > 0 ? app.Name : "?").ToUpperInvariant(),
            19, White, true).Place(Center), colors[app.Id.Sum(c => (int)c) % colors.Length], 11);
        tile.Width = tile.Height = Compact ? 38 : 42;
        if (demo && SampleIcon(app.Id) is { } sample)
        {
            tile.Background = Brushes.Transparent;
            tile.Child = ArtImage("Sample" + sample, tile.Height);
        }
        else if (iconCache.TryGetValue(app.Id, out var cached)) SetIcon(tile, cached);
        else tiles[app.Id] = tile;
        var id = Text(app.Id, 12, Muted);
        ToolTip.SetTip(id, app.Id);
        Control action = app.User ? Button("卸载", "", () => Uninstall(app), "remove", "卸载 " + app.Name).Place(Right)
            : Line(5, Glyph("lock", Muted, 14), Text("系统", 13, Muted)).Place(Right);
        var version = Text(app.Version, 13, Body);
        ToolTip.SetTip(version, app.Version);
        var name = Text(app.Name, 15, bold: true);
        ToolTip.SetTip(name, app.Name);
        var row = Columns(AppWidths, Columns("Auto,*", tile, Stack(3, name, id)
            .Place(HorizontalAlignment.Stretch).Pad(12, 0, 10)), version.Pad(0, 0, 12), Text(Space.Size(app.Size), 13, Body), action);
        row.Height = Compact ? 65 : 68;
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
