using R8C.Core;
using System.Drawing;

namespace R8C.App;

public sealed class MainForm : Form
{
    private readonly ComboBox ports = new(), profile = new(), transport = new();
    private readonly NumericUpDown baud = new();
    private readonly Button connect = new(), loadBin = new(), read = new(), write = new(), cancelFlash = new(), refresh = new(), analyze = new(), identify = new();
    private CancellationTokenSource? flashCts;
    private readonly ComboBox romSize = new();
    private readonly ProgressBar readProgress = new();
    private readonly Label connectionState = new(), fileState = new(), checksumState = new();
    private readonly TextBox log = new();
    private IEcuTransport? activeTransport;
    private FirmwareImage? firmware;
    private HondaEcuInfo? ecuInfo;

    public MainForm()
    {
        Text = "R8C ROM Programmer";
        MinimumSize = new Size(980, 700);
        Size = new Size(1180, 820);
        BackColor = Color.FromArgb(12, 25, 43);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9F);
        BuildUi();
        RefreshPorts();
        foreach (var p in BuiltInProfiles.All) profile.Items.Add(p);
        profile.DisplayMember = "DisplayName";
        if (profile.Items.Count > 0) profile.SelectedIndex = 0;
        SetLog("R8C ROM Programmer ready. ROM read is available for the supplied read-frame profile; ROM write remains disabled pending ECU validation.");
    }

    private Label Label(string text, int x, int y, int w = 150) =>
        new() { Text = text, Location = new Point(x,y), Size = new Size(w,24), ForeColor = Color.Gainsboro };
    private Button Button(string text, int x, int y, int w = 120) =>
        new() { Text = text, Location = new Point(x,y), Size = new Size(w,32), FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(25,75,115), ForeColor = Color.White };
    private void BuildUi()
    {
        var header = new Label { Text = "R8C ROM Programmer", Font = new Font("Segoe UI", 22, FontStyle.Bold),
            Location = new Point(20,15), Size = new Size(600,42), ForeColor = Color.White };
        Controls.Add(header);
        var conn = Group("K-Line / J2534 Connection", 18, 70, 1125, 135);
        conn.Controls.Add(Label("Transport", 15,30,80));
        transport.Items.AddRange(new object[] { "USB K-Line / COM", "J2534" });
        transport.SelectedIndex = 0; transport.Location = new Point(95,27); transport.Width = 175;
        conn.Controls.Add(transport);
        conn.Controls.Add(Label("Adapter / COM", 290,30,100));
        ports.Location = new Point(390,27); ports.Width = 100; conn.Controls.Add(ports);
        refresh.Text = "Refresh"; refresh.Location = new Point(500,25); refresh.Size = new Size(85,32);
        refresh.Click += (_,_) => RefreshPorts(); conn.Controls.Add(refresh);
        conn.Controls.Add(Label("Baud Rate", 600,30,80));
        baud.Location = new Point(680,28); baud.Width = 100; baud.Minimum = 1200; baud.Maximum = 115200; baud.Value = 10400; conn.Controls.Add(baud);
        connect.Text = "Connect"; connect.Location = new Point(800,25); connect.Size = new Size(110,32);
        connect.Click += async (_,_) => await ToggleConnection(); conn.Controls.Add(connect);
        identify.Text = "Identify ECU"; identify.Location = new Point(925,25); identify.Size = new Size(130,32);
        identify.Enabled = false; identify.Click += async (_,_) => await IdentifyEcu(); conn.Controls.Add(identify);
        connectionState.Text = "Status: DISCONNECTED"; connectionState.Location = new Point(15,78);
        connectionState.Size = new Size(500,25); connectionState.ForeColor = Color.LightSkyBlue; conn.Controls.Add(connectionState);
        conn.Controls.Add(Label("ECU ID: —       Part No.: —       Flash Count: —", 15,103,650));

        var prof = Group("ECU Profile", 18, 220, 1125, 90);
        prof.Controls.Add(Label("Manufacturer / Family",15,32,150));
        profile.Location = new Point(170,29); profile.Width = 350; prof.Controls.Add(profile);
        prof.Controls.Add(Label("Profile state: NOT VERIFIED", 550,32,300));

        var fw = Group("Firmware BIN & Checksum", 18, 325, 1125, 145);
        loadBin.Text = "Select BIN..."; loadBin.Location = new Point(15,28); loadBin.Size = new Size(120,34);
        loadBin.Click += async (_,_) => await LoadFirmware(); fw.Controls.Add(loadBin);
        analyze.Text = "Analyze BIN"; analyze.Location = new Point(285,28); analyze.Size = new Size(120,34);
        analyze.Click += (_,_) => AnalyzeFirmware(); fw.Controls.Add(analyze);
        fileState.Text = "No firmware loaded"; fileState.Location = new Point(150,33); fileState.Size = new Size(900,24); fw.Controls.Add(fileState);
        checksumState.Text = "SUM8: —    SUM16: —    CRC32: —"; checksumState.Location = new Point(15,82);
        checksumState.Size = new Size(700,25); fw.Controls.Add(checksumState);
        fw.Controls.Add(Label("Checksum values are informational until ECU-specific rules are confirmed.",15,110,850));

        var ops = Group("ECU Operations", 18, 490, 1125, 105);
        ops.Size = new Size(1125, 125);
        ops.Controls.Add(Label("ROM size (KiB)",15,34,100));
        romSize.Items.AddRange(new object[] { "32", "48", "56", "64 (merge)", "96", "128", "256", "384", "1024" });
        romSize.SelectedIndex = 0; romSize.Location = new Point(115,31); romSize.Width = 90; ops.Controls.Add(romSize);
        read.Text = "Read ROM"; read.Location = new Point(220,30); read.Size = new Size(130,36);
        write.Text = "Write ROM"; write.Location = new Point(360,30); write.Size = new Size(130,36);
        cancelFlash.Text = "Abort Flash"; cancelFlash.Location = new Point(500,30); cancelFlash.Size = new Size(120,36);
        cancelFlash.Enabled = false;
        cancelFlash.Click += (_,_) => { flashCts?.Cancel(); SetLog("Abort requested — waiting for protocol to stop safely."); };
        read.Enabled = false; write.Enabled = false;
        read.Click += async (_,_) => await ReadRomToFile();
        write.Click += async (_,_) => await WriteRom();
        ops.Controls.Add(read); ops.Controls.Add(write); ops.Controls.Add(cancelFlash);
        readProgress.Location = new Point(15,80); readProgress.Size = new Size(1075,18); readProgress.Minimum = 0; readProgress.Maximum = 100; ops.Controls.Add(readProgress);
        ops.Controls.Add(Label("ROM read uses the supplied Honda read-frame definition; confirm ECU family and memory size before reading.",15,53,900));

        var logs = Group("Communication / Protocol Log", 18, 635, 1125, 125);
        log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical;
        log.BackColor = Color.FromArgb(3,10,18); log.ForeColor = Color.LightGreen;
        log.Font = new Font("Consolas", 9); log.Location = new Point(12,25); log.Size = new Size(1095,90);
        logs.Controls.Add(log);
        Controls.AddRange(new Control[] { conn, prof, fw, ops, logs });
    }

    private GroupBox Group(string title, int x, int y, int w, int h)
    {
        var g = new GroupBox { Text = title, Location = new Point(x,y), Size = new Size(w,h),
            ForeColor = Color.DeepSkyBlue, BackColor = Color.FromArgb(17,36,59) };
        return g;
    }
    private void RefreshPorts()
    {
        ports.Items.Clear();
        ports.Items.AddRange(PortDiscovery.GetPorts());
        if (ports.Items.Count > 0) ports.SelectedIndex = 0;
    }
    private async Task ToggleConnection()
    {
        try
        {
            if (activeTransport?.IsConnected == true)
            {
                await activeTransport.DisconnectAsync();
                await activeTransport.DisposeAsync();
                activeTransport = null;
                connect.Text = "Connect"; read.Enabled = false; identify.Enabled = false; write.Enabled = false; ecuInfo = null; connectionState.Text = "Status: DISCONNECTED";
                SetLog("Transport disconnected.");
                return;
            }
            if (transport.SelectedIndex == 1)
            {
                using var dllPicker = new OpenFileDialog
                {
                    Title = "Select adapter J2534 driver DLL",
                    Filter = "J2534 driver (*.dll)|*.dll|All files (*.*)|*.*",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
                };
                var configured = Environment.GetEnvironmentVariable("J2534_DLL");
                if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
                    activeTransport = new J2534Transport(configured);
                else
                {
                    if (dllPicker.ShowDialog() != DialogResult.OK) return;
                    activeTransport = new J2534Transport(dllPicker.FileName);
                }
            }
            else
            {
                if (ports.SelectedItem is not string port) { SetLog("No COM port selected."); return; }
                activeTransport = new SerialKLineTransport(port, (int)baud.Value);
            }
            await activeTransport.ConnectAsync();
            connect.Text = "Disconnect";
            bool j2534Selected = transport.SelectedIndex == 1;
            // The Honda source requires a 70 ms K-Line BREAK. Generic J2534 has no
            // standard BREAK operation, so do not expose read/identify/flash as ready.
            read.Enabled = !j2534Selected;
            identify.Enabled = !j2534Selected;
            write.Enabled = false; ecuInfo = null;
            connectionState.Text = $"Status: CONNECTED — {activeTransport.Name}";
            SetLog(j2534Selected
                ? $"Connected: {activeTransport.Name}. J2534 BREAK is not implemented by the standard API; ECU operations are intentionally disabled."
                : $"Connected: {activeTransport.Name}. ECU protocol handshake not attempted.");
        }
        catch (Exception ex)
        {
            activeTransport = null;
            read.Enabled = false; identify.Enabled = false;
            connect.Text = "Connect";
            connectionState.Text = "Status: CONNECTION FAILED";
            SetLog("Connection error: " + ex.Message);
        }
    }
    private async Task LoadFirmware()
    {
        using var dlg = new OpenFileDialog { Filter = "Firmware BIN (*.bin;*.rom;*.hex)|*.bin;*.rom;*.hex|All files (*.*)|*.*" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            firmware = await FirmwareImage.LoadAsync(dlg.FileName);
            write.Enabled = ecuInfo is not null && activeTransport?.IsConnected == true;
            fileState.Text = $"{firmware.FileName} — {firmware.Length:N0} bytes";
            checksumState.Text = $"SUM8: {Checksums.Sum8(firmware.Data):X2}    SUM16: {Checksums.Sum16(firmware.Data):X4}    CRC32: {Checksums.Crc32(firmware.Data):X8}";
            SetLog($"Loaded firmware: {firmware.FileName} ({firmware.Length} bytes). Original file is not modified.");
        }
        catch (Exception ex) { SetLog("BIN load failed: " + ex.Message); }
    }



    private async Task IdentifyEcu()
    {
        if (activeTransport?.IsConnected != true) return;
        identify.Enabled = false;
        try
        {
            SetLog("Starting Honda ECU init and identification sequence...");
            var session = new HondaEcuSession(activeTransport);
            var info = await session.AttachAndReadInfoAsync();
            ecuInfo = info; write.Enabled = firmware is not null;
            SetLog($"ECU identified: ID={info.EcmId}, FlashCount={info.FlashCount}, Recovery={info.RecoveryMode}, KeepAlive={info.KeepAliveMode}");
            MessageBox.Show($"ECU ID: {info.EcmId}\nFlash Count: {info.FlashCount}\nRecovery Mode: {info.RecoveryMode}",
                "ECU Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { ecuInfo = null; write.Enabled = false; SetLog("ECU identification failed: " + ex.Message); }
        finally { identify.Enabled = activeTransport?.IsConnected == true; }
    }


    private async Task WriteRom()
    {
        if (activeTransport?.IsConnected != true || ecuInfo is null || firmware is null)
        { SetLog("Write requires a connected and identified ECU plus a loaded BIN."); return; }
        var det = new HondaFlashEngine(activeTransport).DetectEcuType(firmware.Data);
        var prompt = $"DESTRUCTIVE ECU FLASH\n\nECM ID: {ecuInfo.EcmId}\nFlash count: {ecuInfo.FlashCount}\nDetected ECU type: {det.EcuType}\nImage: {firmware.FileName} ({firmware.Length:N0} bytes)\n\nConfirm that this is the correct full ROM for this exact ECU and that a verified backup exists. Do not disconnect power or adapter during writing.\n\nContinue?";
        if (MessageBox.Show(prompt, "FINAL FLASH CONFIRMATION", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        write.Enabled = false; read.Enabled = false; identify.Enabled = false;
        cancelFlash.Enabled = true;
        flashCts = new CancellationTokenSource();
        try
        {
            var engine = new HondaFlashEngine(activeTransport) { EcmId = ecuInfo.EcmId };
            engine.Status += m => BeginInvoke(() => SetLog(m));
            engine.Error += m => BeginInvoke(() => SetLog("ERROR: " + m));
            engine.Progress += p => BeginInvoke(() => { readProgress.Value = Math.Clamp((int)p.Percentage,0,100); if(p.Phase=="pre-write") SetLog($"Preparation countdown: {p.Countdown}"); });
            SetLog("FLASH STARTED. Keep stable power and do not disconnect.");
            var result = await engine.FlashAsync(firmware.Data, ct: flashCts.Token);
            SetLog($"FLASH RESULT: success={result.Success}; ECU type={result.EcuType}; bytes={result.Bytes}; {result.Message}");
            MessageBox.Show(result.Message, result.Success ? "Flash completed" : "Flash failed", MessageBoxButtons.OK, result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        }
        catch(Exception ex) { SetLog("FLASH EXCEPTION: " + ex.Message); }
        finally
        {
            cancelFlash.Enabled = false;
            flashCts?.Dispose(); flashCts = null;
            read.Enabled = activeTransport?.IsConnected == true;
            identify.Enabled = activeTransport?.IsConnected == true;
            write.Enabled = activeTransport?.IsConnected == true && ecuInfo is not null && firmware is not null;
        }
    }

    private void AnalyzeFirmware()
    {
        if (firmware is null) { SetLog("Load a BIN file first."); return; }
        var result = FirmwareAnalyzer.Analyze(firmware.Data);
        var details = $"Family: {result.FamilyHint}{Environment.NewLine}ECU hint: {result.EcuTypeHint}{Environment.NewLine}Start offset: {result.StartOffsetHint}{Environment.NewLine}Checksum offset: {result.ChecksumOffsetHint}{Environment.NewLine}Image size: {result.ImageSize:N0} bytes{Environment.NewLine}{Environment.NewLine}- " +
            string.Join(Environment.NewLine + "- ", result.Findings);
        SetLog($"BIN analysis: {result.FamilyHint}; {result.EcuTypeHint}; start {result.StartOffsetHint}; checksum {result.ChecksumOffsetHint}");
        MessageBox.Show(details, "Firmware analysis (read-only)", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task ReadRomToFile()
    {
        if (activeTransport?.IsConnected != true) { SetLog("Connect an adapter first."); return; }
        if (romSize.SelectedItem is not string sizeText) return;
        var is64 = sizeText.StartsWith("64", StringComparison.Ordinal);
        var size = is64 ? 64 : int.Parse(sizeText);
        byte[]? stock = null;
        if (is64)
        {
            using var stockDialog = new OpenFileDialog { Filter = "64 KiB stock BIN (*.bin)|*.bin", Title = "Select exact 64 KiB stock image" };
            if (stockDialog.ShowDialog() != DialogResult.OK) return;
            stock = await File.ReadAllBytesAsync(stockDialog.FileName);
            if (stock.Length != 65536) { MessageBox.Show("Stock image must be exactly 65536 bytes.", "Invalid stock image"); return; }
        }
        var confirm = MessageBox.Show(
            $"Read {size} KiB from the connected ECU? Confirm that the selected ECU family and memory size match the target.",
            "Confirm ROM read", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes) return;
        using var save = new SaveFileDialog { Filter = "BIN firmware (*.bin)|*.bin", FileName = $"ECU_Read_{size}KB.bin" };
        if (save.ShowDialog() != DialogResult.OK) return;
        read.Enabled = false; readProgress.Value = 0;
        try
        {
            var progress = new Progress<RomReadProgress>(p =>
            {
                readProgress.Value = Math.Clamp((int)(p.Completed * 100L / p.Total), 0, 100);
            });
            SetLog($"Starting ROM read: {size} KiB. Ensure the ECU is already in its authorized read session.");
            var bytes = await RomReadEngine.ReadAsync(activeTransport, size, stock64KiB: stock, progress: progress, log: SetLog);
            await File.WriteAllBytesAsync(save.FileName, bytes);
            SetLog($"ROM read saved: {save.FileName} ({bytes.Length:N0} bytes). CRC32={Checksums.Crc32(bytes):X8}");
            MessageBox.Show("ROM read completed and saved.", "R8C ROM Programmer", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            SetLog("ROM read failed: " + ex.Message);
            MessageBox.Show(ex.Message, "ROM read failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { read.Enabled = activeTransport?.IsConnected == true; }
    }
    private void SetLog(string message) => log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
}
