namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Entry[]? entries;
    private int fileIndex;
    private string directory = "/";
    private string? backupStatus;

    private async Task LoadFiles(string path)
    {
        Entry[]? result = null;
        if (demo) result = Examples.Files(path);
        else if (phone != null)
            await Work("正在读取文件", async token => result = await Devices.BrowseAsync(phone.Target, path, token), 90);
        if (result != null)
        {
            if (path != directory) fileSearch = "";
            entries = result; directory = path; fileIndex = 0;
        }
        RenderPage();
    }

    private string fileSearch = "";
    private bool showList;

    private Control FileIcon(Entry item, double height)
    {
        if (!item.Folder) return Box(Glyph("file", Accent, height * .61), Tint, 10, height * .18).Place(Center);
        var icon = item.Name switch
        {
            "DCIM" => "camera", "Downloads" => "download", "PhotoData" or "Photos" => "image",
            "Recordings" => "wave", "Books" => "book", "Music" or "iTunes_Control" => "music",
            "Podcasts" or "Radio" => "record", "Ringtones" => "music", "Documents" => "file", _ => null
        };
        var folder = new Panel { Width = height * 100 / 84, Height = height };
        folder.Children.Add(ArtImage("Directory", height));
        if (icon != null) folder.Children.Add(Glyph(icon, "#1552A7", height * .3).Place(Center).Pad(0, height * .21));
        return folder.Place(Center);
    }

    private Control FileItem(Entry item)
    {
        var open = Button("", "", async () =>
        {
            if (item.Folder) await LoadFiles(item.Path);
            else Export(item);
        }, tip: (item.Folder ? "打开 " : "导出 ") + item.Name);
        var export = Button("", "download", () => Export(item), tip: "导出到电脑 " + item.Name);
        var label = Text(item.Name, 14, bold: true);
        ToolTip.SetTip(label, item.Name);
        var date = item.Date?.ToLocalTime();
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Place(HorizontalAlignment.Stretch);
        if (showList)
        {
            open.Content = Columns("Auto,*,106,150", FileIcon(item, 36), label.Pad(14, 0, 10),
                Text(item.Folder ? "文件夹" : Space.Size(item.Size), 13, Body),
                Text(date?.ToString("yyyy-MM-dd  HH:mm") ?? "—", 13, Muted));
            open.Padding = new(8, 0);
            open.Height = 58;
            return Columns("*,56", open, export.Place(Right));
        }
        open.Padding = new(4, 0);
        var caption = item.Folder ? date?.ToString("yyyy-MM-dd") ?? "文件夹" : Space.Size(item.Size);
        open.Content = Stack(4, FileIcon(item, Compact ? 60 : 76), label.Place(Center),
            Text(caption, 12, Muted).Place(Center));
        open.Height = Compact ? 126 : 158;
        var tile = Box(new Panel { Children = { open, export.Place(Right, VerticalAlignment.Top).Pad(0, 4, 4) } },
            Dark ? "#242B3A" : "#F6F8FC", 14);
        tile.Margin = new(6);
        return tile;
    }

    private Control Breadcrumbs()
    {
        string parent = directory[..Math.Max(1, directory.TrimEnd('/').LastIndexOf('/'))];
        var up = Button("", "back", async () => await LoadFiles(parent), "soft", "返回上层");
        up.IsEnabled = directory != "/";
        if (directory == "/")
            return Line(12, up, Glyph("folder", Accent, 20), Text("媒体目录", 16, bold: true));
        var home = Button("媒体目录", "folder", async () => await LoadFiles("/"), "link");
        var current = Text(directory.Split('/').Last(), 15, bold: true);
        ToolTip.SetTip(current, directory);
        var path = Line(4, up, home, Glyph("chevron", Muted, 15));
        if (parent != "/")
        {
            var back = Button(parent.Split('/').Last(), "", async () => await LoadFiles(parent), "link", parent);
            back.MaxWidth = Compact ? 92 : 140;
            if (parent.Count(ch => ch == '/') > 1) path.Children.Add(Text("…", 14, Muted));
            path.Children.Add(back);
            path.Children.Add(Glyph("chevron", Muted, 15));
        }
        return Columns("Auto,*", path, current.Pad(10, 0, 8));
    }

    private Control FilesView()
    {
        var list = Stack(0).Pad(0, 0, 8);
        var scroll = Scroll(list);
        var count = Text("", 13, Muted);
        var pager = new ContentControl();
        void Update()
        {
            list.Children.Clear();
            scroll.Offset = default;
            var result = (entries ?? []).Where(e => e.Name.Contains(fileSearch.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            count.Text = $"{result.Length} 项";
            pager.Content = Pager(result.Length, fileIndex, i => { fileIndex = i; Update(); });
            if (result.Length == 0)
            {
                list.Children.Add(entries == null ? Empty("folder", "无法读取目录", "请检查连接后刷新。")
                    : entries.Length == 0 ? Empty("folder", "文件夹为空", "可以返回上层目录继续浏览。")
                    : Empty("search", "没有匹配的文件", "请换个关键词或按 Esc 清除搜索。"));
                return;
            }
            var items = result.Skip(fileIndex * PageLength).Take(PageLength);
            if (showList)
            {
                list.Children.Add(Columns("*,106,158,56", Text("名称", 13, Muted), Text("类型或大小", 13, Muted),
                    Text("修改时间", 13, Muted), Text("导出", 13, Muted).Place(Right)).Pad(8, 8, 0, 12));
                foreach (var item in items)
                {
                    list.Children.Add(Divider());
                    list.Children.Add(FileItem(item));
                }
            }
            else
            {
                var grid = new UniformGrid { Columns = 4, Margin = new(-6, -6, -6, 0) };
                foreach (var item in items) grid.Children.Add(FileItem(item));
                list.Children.Add(grid);
            }
        }
        var search = Search("搜索当前目录", fileSearch, value =>
        {
            if (fileSearch == value) return;
            fileSearch = value; fileIndex = 0; Update();
        });
        search.Width = Compact ? 180 : 224;
        var modes = Segments(Button("", "grid", () => { showList = false; RenderPage(); }, showList ? "" : "selected", "网格视图"),
            Button("", "list", () => { showList = true; RenderPage(); }, showList ? "selected" : "", "列表视图"));
        var head = Columns("*,Auto", Breadcrumbs(), Line(12, search, modes));
        Update();
        var note = Columns("Auto,*,Auto", Line(8, Glyph("info", Muted, 16),
            Text("仅显示 iOS 开放的媒体目录，导出时会新建文件夹。", 13, Muted)), count.Place(Right).Pad(0, 0, 8), pager);
        return Card(Rows("Auto,*,Auto,Auto", head.Pad(0, 0, 0, Gap + 4), scroll, Divider(), note.Pad(0, 14)));
    }

    private async Task<string?> ChooseFolder(string title)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = title });
            return folders.FirstOrDefault()?.TryGetLocalPath();
        }
        catch (Exception e) { Toast(Failure(e)); return null; }
    }

    private async void Export(Entry entry)
    {
        if (demo || phone == null) { Toast("请连接真实设备后导出文件"); return; }
        var current = phone;
        string? folder = await ChooseFolder("选择导出位置");
        if (folder == null || current != phone || demo) return;
        if (await Work("正在导出 " + entry.Name, token => Devices.ExportAsync(current.Target, entry, folder, token), 0))
            Toast("已导出到所选目录中的新文件夹");
    }

    private Control BackupView()
    {
        if (phone is not { } p) return Overview();
        var intro = Stack(0, Badge("完整备份", Accent, Dark ? "#1F3153" : "#EDFFFFFF"),
            Text("将 iPhone 备份到电脑", Compact ? 24 : 29, bold: true).Pad(0, 12, 0, 6),
            Text("每次新建独立目录，保留以往的备份。", 14, Body),
            Button("选择备份位置", "folder", Backup, "primary").Place(Left).Pad(0, Compact ? 16 : 24));
        var banner = IllustratedBanner("Vault", intro, Compact ? 210 : 252);
        var source = Card(Columns("Auto,*,Auto", ArtImage("Mini", Compact ? 52 : 64),
            Stack(6, Text(p.Name, 16, bold: true), Text($"{p.Model}   ·   iOS {p.Version}   ·   {p.Target.Link}", 13, Muted))
                .Place(HorizontalAlignment.Stretch).Pad(16, 0, 12),
            Stack(4, Text("设备已用空间", 12, Muted).Place(Right),
                Text(Space.Size(p.Space?.Used), 20, bold: true).Place(Right)).Place(Right)), Compact ? 14 : 20);
        var steps = Stack(Gap, Text("备份前的准备", 17, bold: true));
        void Step(string icon, string color, string bg, string title, string detail)
        {
            var tile = Box(Glyph(icon, color, 20), bg, 12, 10);
            steps.Children.Add(Columns("Auto,*", tile.Place(Center),
                Stack(4, Text(title, 15, bold: true), Text(detail, 13, Muted, wrap: true)).Pad(14, 0)));
        }
        Step("drive", Accent, Tint, "检查磁盘空间", "选择文件夹后会检查磁盘余量。实际备份大小可能与设备已用空间不同。");
        Step("shield", Good, Positive, "确认加密状态", "备份沿用手机的加密设置。请妥善保管密码，未加密的备份可能包含可直接读取的私人数据。");
        Step("usb", Violet, Lavender, "保持设备连接", "解锁 iPhone 并按手机提示确认。备份完成前请勿断开连接或启停 USB 投屏。");
        var view = Stack(Gap, banner);
        if (backupStatus != null) view.Children.Add(Notice("上次操作", backupStatus, "backup"));
        view.Children.Add(source);
        view.Children.Add(Card(steps));
        return Scroll(view);
    }

    private async void Backup()
    {
        if (demo || phone == null) { Toast("请连接真实设备后备份"); return; }
        var current = phone;
        string? folder = await ChooseFolder("选择备份位置");
        if (folder == null || current != phone || demo) return;
        bool encrypted = false;
        iMobileDevice.Managed.Backup.BackupSpaceInfo? space = null;
        if (!await Work("检查备份条件", async token => (encrypted, space) = await Devices.PreflightAsync(current.Target, folder, token))) return;
        var detail = $"设备    {current.Name}（{current.Target.Hint}）\n目录    {folder}\n可用空间    {Space.Size(space!.DestinationFreeBytes)}\n设备数据    {Space.Size(space.DeviceDataUsedBytes)}\n" +
            (encrypted ? "将使用手机现有的备份加密设置。" : "注意：手机未启用备份加密，文件可能包含可直接读取的私人数据。");
        if (space.DestinationSmallerThanDeviceUsage == true) detail += "\n目标盘余量小于设备已用数据量，备份可能失败。";
        if (!await Confirm("确认创建完整备份", detail, "开始备份")) return;
        var progress = new Progress<double>(p =>
        {
            if (jobText != null) jobText.Text = p >= 100 ? "正在完成快照写入…" : $"正在传输  {p:0.0}%";
        });
        var success = await Work("正在创建备份，请保持连接",
            token => Devices.BackupAsync(current.Target, folder, encrypted, progress, token), 0);
        backupStatus = success ? $"完整备份已保存到 {folder} 下的新目录。" : "本次备份未完成。请检查连接和磁盘空间。";
        RenderPage();
    }
}
