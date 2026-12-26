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
        if (result != null) { entries = result; directory = path; fileIndex = 0; }
        RenderPage();
    }

    private Control FilesView()
    {
        var list = Stack(0).Pad(0, 0, 10);
        var up = Button("", "back", async () => await LoadFiles(directory[..Math.Max(1, directory.TrimEnd('/').LastIndexOf('/'))]),
            "soft", "返回上层");
        up.IsEnabled = directory != "/";
        var head = Columns("Auto,*,Auto", up, Text("媒体目录  " + directory, 16, bold: true).Pad(14, 0, 8),
            Text($"{entries?.Length ?? 0} 项", 13, Muted));
        foreach (var item in (entries ?? []).Skip(fileIndex * PageLength).Take(PageLength))
        {
            if (list.Children.Count > 0) list.Children.Add(Divider());
            var tile = Box(Glyph(item.Folder ? "folder" : "file", Accent, 20), Tint, 10, 9);
            var name = Text(item.Name, 14, bold: true);
            ToolTip.SetTip(name, item.Name);
            var open = Button("", "", async () => { if (item.Folder) await LoadFiles(item.Path); else Export(item); }, tip: item.Folder ? "打开文件夹" : "导出文件");
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            open.Content = Columns("Auto,*,Auto", tile, name.Pad(14, 0, 10),
                item.Folder ? Glyph("chevron", Muted, 15) : Text(Space.Size(item.Size), 13, Muted));
            var row = Columns("*,154,58", open.Place(HorizontalAlignment.Stretch),
                Text(item.Date?.ToLocalTime().ToString("yyyy-MM-dd  HH:mm") ?? "—", 13, Muted),
                Button("", "download", () => Export(item), "soft", "导出到电脑").Place(Right));
            row.Height = 62;
            list.Children.Add(row);
        }
        if (list.Children.Count == 0)
            list.Children.Add(Text(entries == null ? "无法读取，请刷新重试" : "文件夹为空", 14, Muted).Place(Center).Pad(0, 60));
        return Card(Rows("Auto,Auto,*,Auto", head.Pad(0, 0, 0, 18), Divider(), Scroll(list),
            Columns("*,Auto", Text("仅显示 iOS 允许访问的 AFC 媒体目录。导出会创建新文件夹。", 13, Muted, wrap: true).Pad(0, 0, 8),
                Pager(entries?.Length ?? 0, fileIndex, i => { fileIndex = i; RenderPage(); })).Pad(0, 14)));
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
        var hero = Stack(16, Box(Glyph("backup", Accent, 36), Tint, 22, 20).Place(Center),
            Text("为 iPhone 创建本地备份", 23, bold: true).Place(Center),
            Text("选择保存位置后，先检查可用空间和设备的备份加密设置。", 14, Muted).Place(Center),
            Button("选择备份位置", "folder", Backup, "primary").Place(Center).Pad(0, 10));
        hero.Margin = new(0, 20);
        var view = Stack(16, Card(hero), Notice("备份前请确认",
            "每次都会在新目录中创建完整备份。请保持手机解锁并按提示确认。备份沿用设备的加密设置，未加密的文件可能包含隐私信息。请妥善保管备份和密码。", "shield"));
        if (backupStatus != null) view.Children.Add(Notice("上次操作", backupStatus, "backup"));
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
