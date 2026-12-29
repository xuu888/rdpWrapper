using sergiye.Common;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace rdpWrapper {

  internal partial class MainForm : Form {

    private const string AppTitle = "RDP 包装器";
    private const string CaptionInstall = "安装";
    private const string CaptionUninstall = "卸载";
    private int oldPort;
    private string wrapperIniLastPath;
    private DateTime wrapperIniLastChecked = DateTime.MinValue;
    private bool wrapperIniLastSupported;
    private readonly Timer refreshTimer;
    private readonly Logger logger;
    private readonly Wrapper wrapper;
    private readonly PersistentSettings settings;
    private SupportedWrappers preferredWrapper;
    private readonly UserOption showAntivirusWarn;
    private readonly UserOption addDefenderExclusion;
    private readonly UserOption setFirewallRule;
    private readonly ThemedWindowTitle windowTitle;

    public MainForm(bool offline) {

      InitializeComponent();

      Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
      var appArch = Environment.Is64BitProcess ? "x64" : "x86";
      var sysArch = Environment.Is64BitOperatingSystem ? "x64" : "x86";
      var arch = appArch != sysArch ? $"{appArch}/{sysArch}" : appArch;
      Text = $"{AppTitle} {arch}";

      settings = new PersistentSettings();
      settings.Load();
      InitializeTheme();

      windowTitle = ThemedWindowTitle.Attach(this, mainMenu, WindowTitleStyle.ThemeColors);
      windowTitle.Bar.SizeChanged += (_, _) => FitHeight(!txtLog.Visible);
      MinimumSize = new Size(Width, 0);

      var showLog = new UserOption("showLog", true, showLogToolStripMenuItem, settings);
      showLog.Changed += delegate {
        SetLogVisible(showLogToolStripMenuItem.Checked);
      };
      ApplyLogState(showLog.Value);
      var portable = new UserOption("portable", false, storeSeiingsInFileToolStripMenuItem, settings);
      portable.Changed += delegate {
        settings.IsPortable = portable.Value;
      };
      showAntivirusWarn = new UserOption("showAntivirusWarn", true, showAntivirusWarnMenuItem, settings);
      addDefenderExclusion = new UserOption("addDefenderExclusion", true, addDefenderExclusionMenuItem, settings);
      setFirewallRule = new UserOption("setFirewallRule", true, addFirewallRuleMenuItem, settings);
      var checkForUpdates = new UserOption("checkForUpdates", true, checkForUpdatesMenuItem, settings);
      var autoUpdate = new UserOption("autoUpdate", false, autoUpdateMenuItem, settings);
      var updateTimerStarted = false;
      void ApplyUpdateOptions() {
        autoUpdateMenuItem.Enabled = checkForUpdates.Value;
        Updater.AutoUpdate = checkForUpdates.Value && autoUpdate.Value;
        if (checkForUpdates.Value && !offline && !updateTimerStarted) {
          updateTimerStarted = true;
          Updater.Subscribe(null, null, null, Updater.AutoUpdate); // only starts the timer
        }
      }
      checkForUpdates.Changed += (_, _) => {
        ApplyUpdateOptions();
        if (!checkForUpdates.Value && updateTimerStarted)
          logger.Log("Checking for updates will be disabled after the application restart.", Logger.StateKind.Info);
      };
      autoUpdate.Changed += (_, _) => ApplyUpdateOptions();

      if (!Enum.TryParse(settings.GetValue("preferredWrapper", "TermWrap"), out preferredWrapper)){
        preferredWrapper = SupportedWrappers.TermWrap;
      }
      foreach (SupportedWrappers wrap in Enum.GetValues(typeof(SupportedWrappers))) {
        var menuItem = new ToolStripRadioButtonMenuItem(wrap.ToString(), null, (sender, _) => {
          if (sender is not ToolStripRadioButtonMenuItem menuItem || !Enum.TryParse(menuItem.Text, out preferredWrapper))
            return;
          settings.SetValue("preferredWrapper", preferredWrapper.ToString());
          menuItem.Checked = true;
        });
        wrapperToInstallMenuItem.DropDownItems.Add(menuItem);
        if (wrap == preferredWrapper)
          menuItem.Checked = true;
      }

      logger = new Logger();
      logger.OnNewLogEvent += AddToLog;
      logger.Log($"程序已启动：{AppTitle} v{Updater.CurrentVersion} {arch}", Logger.StateKind.Info, false);

      wrapper = new Wrapper(logger);

      rgNLAOptions.Items.AddRange([
        "仅图形界面身份验证",
        "默认 RDP 身份验证",
        "网络级身份验证（NLA）"
      ]);
      rgShadowOptions.Items.AddRange([
        "禁用会话影子",
        "经用户允许的完全控制",
        "未经允许的完全控制",
        "经用户允许的仅查看",
        "未经允许的仅查看"
      ]);

      refreshTimer = new Timer();
      refreshTimer.Tick += TimerTick;
      refreshTimer.Interval = 1000;

      Load += (_, _) => {
        FitHeight(true);
        RestorePosition();
        wrapper.FixFolderSecurity();
        RefreshSystemSettings();
        TimerTick(null, EventArgs.Empty);
        refreshTimer.Enabled = true;

        cbxSingleSessionPerUser.CheckedChanged += (_, _) => { wrapper.SingleSessionPerUser = cbxSingleSessionPerUser.Checked; };
        cbxAllowTSConnections.CheckedChanged += (_, _) => { wrapper.AllowTsConnections = cbxAllowTSConnections.Checked; };
        cbDontDisplayLastUser.CheckedChanged += (_, _) => { wrapper.DontDisplayLastUser = cbDontDisplayLastUser.Checked; };
        cbxDisableSecurityWarning.CheckedChanged += (_, _) => { wrapper.DisableSecurityWarning = cbxDisableSecurityWarning.Checked; };
        cbxRestrictClientUsbRedirection.CheckedChanged += (_, _) => { wrapper.RestrictUsbRedirection = cbxRestrictClientUsbRedirection.Checked; };
        rgShadowOptions.SelectedIndexChanged += (_, _) => { wrapper.ShadowOptions = rgShadowOptions.SelectedIndex; };
        cbxHonorLegacy.CheckedChanged += (_, _) => { wrapper.HonorLegacy = cbxHonorLegacy.Checked; };
        cbxAllowPlaybackRedirect.CheckedChanged += (_, _) => { wrapper.AllowHostPlaybackRedirect = cbxAllowPlaybackRedirect.Checked; };
        cbxAllowAudioCapture.CheckedChanged += (_, _) => { wrapper.AllowClientAudioCapture = cbxAllowAudioCapture.Checked; };
        cbxAllowVideoCapture.CheckedChanged += (_, _) => { wrapper.AllowClientVideoCapture = cbxAllowVideoCapture.Checked; };
        cbxAllowPnp.CheckedChanged += (_, _) => { wrapper.AllowPnpRedirect = cbxAllowPnp.Checked; };

        numRDPPort.ValueChanged += (_, _) => {
          var newPort = (int)numRDPPort.Value;
          if (oldPort != newPort) {
            if (setFirewallRule.Value) {
              try {
                dynamic fwPolicy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")); //INetFwPolicy2
                dynamic inboundRule = null; //INetFwRule
                try {
                  inboundRule = fwPolicy.Rules.Item(Updater.ApplicationName);
                }
                catch (FileNotFoundException) {
                  //ignore
                }
                var createNewRule = inboundRule != null;
                if (inboundRule == null) {
                  inboundRule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule"));
                  inboundRule.Name = Updater.ApplicationName;
                }

                inboundRule.Enabled = true;
                inboundRule.Action = 1;// NET_FW_ACTION_.NET_FW_ACTION_ALLOW;
                inboundRule.Protocol = 6; // TCP
                inboundRule.LocalPorts = newPort.ToString();
                inboundRule.Profiles = fwPolicy.CurrentProfileTypes;

                if (!createNewRule) {
                  fwPolicy.Rules.Add(inboundRule);
                  logger.Log($"已为端口 {newPort} 添加防火墙规则", Logger.StateKind.Info);
                }
                else {
                  logger.Log($"防火墙规则已更新为使用端口 {newPort}", Logger.StateKind.Info);
                }
              }
              catch (Exception ex) {
                logger.Log($"配置防火墙出错：" + ex.Message, Logger.StateKind.Error);
              }
            }
            oldPort = wrapper.RdpPort = newPort;
          }
        };
        numMaxConnections.ValueChanged += (_, _) => {
          wrapper.MaximumConnectionsAllowed = (int)numMaxConnections.Value;
        };

        rgNLAOptions.SelectedIndexChanged += (_, _) => {
          switch (rgNLAOptions.SelectedIndex) {
            case 0:
              wrapper.UserAuthentication = 0;
              wrapper.SecurityLayer = 0;
              break;
            case 1:
              wrapper.UserAuthentication = 0;
              wrapper.SecurityLayer = 1;
              break;
            case 2:
              wrapper.UserAuthentication = 1;
              wrapper.SecurityLayer = 2;
              break;
          }
        };
      };

      FormClosed += (_, _) => {
        SavePosition();
      };

      // the check started by the user and About need the handlers even when the timer is not started
      Updater.OnMessage += (message, isError) => {
        if (InvokeRequired)
          Invoke(new Action(() => MessageBox.Show(message, Updater.ApplicationName, MessageBoxButtons.OK, isError ? MessageBoxIcon.Warning : MessageBoxIcon.Information)));
        else
          MessageBox.Show(message, Updater.ApplicationName, MessageBoxButtons.OK, isError ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
      };
      Updater.OnQuestion += message => InvokeRequired
        ? (bool)Invoke(new Func<bool>(() => MessageBox.Show(this, message, Updater.ApplicationName, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK))
        : MessageBox.Show(this, message, Updater.ApplicationName, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
      Updater.OnExit += () => { btnClose_Click(null, EventArgs.Empty); };
      ApplyUpdateOptions();
    }

    protected override void WndProc(ref Message m) {

      base.WndProc(ref m);
      if (m.Msg == WinApiHelper.WM_SHOWME) {
        if (WindowState == FormWindowState.Minimized)
          WindowState = FormWindowState.Normal;
        BringToFront();
        Activate();
        bool top = TopMost;
        TopMost = true;
        TopMost = top;
      }
    }

    private void ApplyLogState(bool visible) {
      FormBorderStyle = visible ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog;
      txtLog.Visible = visible;
    }

    private void SetLogVisible(bool visible) {
      ApplyLogState(visible);
      FitHeight(true);
    }

    // The title drawn by the program is a part of the client area, so the height of the frame is measured each time.
    private void FitHeight(bool resize) {
      var fixedHeight = Height - ClientSize.Height + windowTitle.Bar.Height + gbxStatus.Height + gbxGeneralSettings.Height;
      MinimumSize = new Size(MinimumSize.Width, fixedHeight);
      if (resize)
        Height = fixedHeight + (txtLog.Visible ? 100 : 0);
    }

    private void checkFoNewVersionToolStripMenuItem_Click(object sender, EventArgs e) {
      Updater.CheckForUpdates(Updater.CheckUpdatesMode.AllMessages);
    }

    private void siteToolStripMenuItem_Click(object sender, EventArgs e) {
      Updater.VisitAppSite();
    }

    private void aboutToolStripMenuItem_Click(object sender, EventArgs e) {
      Updater.ShowAbout();
    }

    private void RefreshSystemSettings() {
      try {
        logger.Log("正在读取系统配置...");

        cbxSingleSessionPerUser.Checked = wrapper.SingleSessionPerUser;
        cbxAllowTSConnections.Checked = wrapper.AllowTsConnections;
        cbxHonorLegacy.Checked = wrapper.HonorLegacy;
        numRDPPort.Value = oldPort = wrapper.RdpPort;
        numMaxConnections.Enabled = OSHelper.IsWindowsServer || OSHelper.IsWin11_25H2_OrGreater;
        numMaxConnections.Value = wrapper.MaximumConnectionsAllowed;

        rgNLAOptions.SelectedIndex = wrapper.SecurityLayer switch {
          0 when wrapper.UserAuthentication == 0 => 0,
          1 when wrapper.UserAuthentication == 0 => 1,
          2 when wrapper.UserAuthentication == 1 => 2,
          _ => rgNLAOptions.SelectedIndex
        };

        rgShadowOptions.SelectedIndex = wrapper.ShadowOptions;
        cbDontDisplayLastUser.Checked = wrapper.DontDisplayLastUser;
        cbxDisableSecurityWarning.Checked = wrapper.DisableSecurityWarning;
        cbxRestrictClientUsbRedirection.Checked = wrapper.RestrictUsbRedirection ?? false;
        cbxAllowPlaybackRedirect.Checked = wrapper.AllowHostPlaybackRedirect;
        cbxAllowAudioCapture.Checked = wrapper.AllowClientAudioCapture;
        cbxAllowVideoCapture.Checked = wrapper.AllowClientVideoCapture;
        cbxAllowPnp.Checked = wrapper.AllowPnpRedirect;

        logger.Log(" 完成", Logger.StateKind.Info, false);
      }
      catch (Exception ex) {
        var message = "加载设置出错：" + ex.Message;
        logger.Log(message, Logger.StateKind.Error);
        //MessageBox.Show(message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
    }

    private void btnClose_Click(object sender, EventArgs e) {
      if (InvokeRequired) {
        Invoke(new EventHandler(btnClose_Click), sender, e);
        return;
      }
      Close();
    }

    private void InitializeTheme() {
      const string themesResources = "rdpWrapper.themes";
      ThemeSupport.Initialize(settings.GetValue("theme", ThemeSupport.AutoId), id => settings.SetValue("theme", id), themesResources);
      var currentItem = CustomTheme.FillThemesMenu((title, theme, onClick) => {
        if (theme == null && onClick == null) {
          themeMenuItem.DropDownItems.Add(new ToolStripSeparator());
          return null;
        }
        var item = new ToolStripRadioButtonMenuItem(ThemeCaption(title), null, onClick);
        themeMenuItem.DropDownItems.Add(item);
        return item;
      }, null, ThemeSupport.CurrentId, themesResources);
      if (currentItem != null)
        currentItem.Checked = true;
    }

    // 主题菜单项由 SergiyE.Common.UI 依赖生成，这里只做显示名映射
    private static string ThemeCaption(string title) {
      switch (title) {
        case "Light": return "浅色";
        case "Dark": return "深色";
        case "Auto": return "自动";
        case "System": return "跟随系统";
        default: return title;
      }
    }

    protected override void OnHandleCreated(EventArgs e) {
      base.OnHandleCreated(e);
      ThemeSupport.Apply(this);
    }

    private void btnRestartService_Click(object sender, EventArgs e) {
      try {
        SetControlsState(false);
        //todo: async
        wrapper.RestartService();
      }
      catch (Exception ex) {
        var message = "重启服务出错：" + ex.Message;
        logger.Log(message, Logger.StateKind.Error);
        MessageBox.Show(message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
      finally {
        SetControlsState(true);
      }
    }

    private void TimerTick(object sender, EventArgs e) {

      bool? checkSupported = false;
      var wrapperInstalled = wrapper.CheckWrapperInstalled();
      switch (wrapperInstalled) {
        case WrapperInstalledState.Unknown:
          lblWrapperStateValue.Text = "未知";
          lblWrapperStateValue.ForeColor = Theme.Current.InfoColor;
          uninstallMenuItem.Enabled = installMenuItem.Enabled = btnInstall.Enabled = btnInstall.Visible = false;
          break;
        case WrapperInstalledState.NotInstalled:
          lblWrapperStateValue.Text = "未安装";
          lblWrapperStateValue.ForeColor = Theme.Current.InfoColor;
          installMenuItem.Enabled = btnInstall.Enabled = btnInstall.Visible = true;
          uninstallMenuItem.Enabled = false;
          btnInstall.Text = CaptionInstall;
          break;
        case WrapperInstalledState.RdpWrap:
          lblWrapperStateValue.Text = "RdpWrap";
          lblWrapperStateValue.ForeColor = Theme.Current.MessageColor;
          string wrapperIniPath = null;
          if (!wrapper.WrapperPath.IsNullOrEmpty()) {
            var wrappedDir = Path.GetDirectoryName(wrapper.WrapperPath);
            if (wrappedDir != null) {
              wrapperIniPath = Path.Combine(wrappedDir, Wrapper.RdpWrapIniName);
              checkSupported = File.Exists(wrapperIniPath);
            }
          }
          if (wrapperIniPath != wrapperIniLastPath) {
            wrapperIniLastPath = wrapperIniPath;
            wrapperIniLastChecked = DateTime.MinValue;
          }
          installMenuItem.Enabled = false;
          uninstallMenuItem.Enabled = btnInstall.Enabled = btnInstall.Visible = true;
          btnInstall.Text = CaptionUninstall;
          break;
        case WrapperInstalledState.ThirdParty:
          lblWrapperStateValue.Text = "第三方";
          lblWrapperStateValue.ForeColor = Theme.Current.WarnColor;
          uninstallMenuItem.Enabled = installMenuItem.Enabled = btnInstall.Enabled = btnInstall.Visible = false;
          break;
        case WrapperInstalledState.TermWrap:
          lblWrapperStateValue.Text = "TermWrap";
          lblWrapperStateValue.ForeColor = Theme.Current.MessageColor;
          checkSupported = null;
          wrapperIniLastChecked = DateTime.MinValue;
          wrapperIniLastPath = null;
          installMenuItem.Enabled = false;
          uninstallMenuItem.Enabled = btnInstall.Enabled = btnInstall.Visible = true;
          btnInstall.Text = CaptionUninstall;
          break;
      }

      switch (wrapper.GetServiceState()) {
        case ServiceControllerStatus.Stopped:
          lblServiceStateValue.Text = "已停止";
          lblServiceStateValue.ForeColor = Theme.Current.WarnColor;
          break;
        case ServiceControllerStatus.StartPending:
          lblServiceStateValue.Text = "正在启动...";
          lblServiceStateValue.ForeColor = Theme.Current.ForegroundColor;
          break;
        case ServiceControllerStatus.StopPending:
          lblServiceStateValue.Text = "正在停止...";
          lblServiceStateValue.ForeColor = Theme.Current.ForegroundColor;
          break;
        case ServiceControllerStatus.Running:
          lblServiceStateValue.Text = "运行中";
          lblServiceStateValue.ForeColor = Theme.Current.MessageColor;
          break;
        case ServiceControllerStatus.ContinuePending:
          lblServiceStateValue.Text = "正在恢复...";
          lblServiceStateValue.ForeColor = Theme.Current.ForegroundColor;
          break;
        case ServiceControllerStatus.PausePending:
          lblServiceStateValue.Text = "正在挂起...";
          lblServiceStateValue.ForeColor = Theme.Current.ForegroundColor;
          break;
        case ServiceControllerStatus.Paused:
          lblServiceStateValue.Text = "已挂起";
          lblServiceStateValue.ForeColor = Theme.Current.ForegroundColor;
          break;
        default:
          lblServiceStateValue.Text = "未知";
          lblServiceStateValue.ForeColor = Theme.Current.ForegroundColor;
          break;
      }

      if (WinStationHelper.IsListenerWorking()){
        lblListenerStateValue.Text = "正在侦听";
        lblListenerStateValue.ForeColor = Theme.Current.MessageColor;
      }
      else {
        lblListenerStateValue.Text = "未侦听";
        lblListenerStateValue.ForeColor = Theme.Current.WarnColor;
      }

      if (wrapper.WrapperPath.IsNullOrEmpty() || !File.Exists(wrapper.WrapperPath)) {
        lblWrapperVersion.Text = "不可用";
        lblWrapperVersion.ForeColor = Theme.Current.WarnColor;
      }
      else {
        var versionInfo = FileVersionInfo.GetVersionInfo(wrapper.WrapperPath);
        lblWrapperVersion.Text = Wrapper.GetVersionString(versionInfo);
        lblWrapperVersion.ForeColor = Theme.Current.ForegroundColor;
      }

      if (!File.Exists(wrapper.TermSrvFile)) {
        txtServiceVersion.Text = "不可用";
        txtServiceVersion.ForeColor = Theme.Current.WarnColor;
      }
      else {
        var versionInfo = FileVersionInfo.GetVersionInfo(wrapper.TermSrvFile);
        txtServiceVersion.Text = Wrapper.GetVersionString(versionInfo);
        txtServiceVersion.ForeColor = Theme.Current.ForegroundColor;

#if LITEVERSION
        btnGenerate.Visible = false;
#else
        editWrapIniMenuItem.Enabled = generateMenuItem.Enabled = btnGenerate.Enabled = btnGenerate.Visible = wrapperInstalled == WrapperInstalledState.RdpWrap;
#endif
        lblSupported.Visible = checkSupported is true;
        if (checkSupported is true) {
          if (versionInfo.FileMajorPart == 6 && versionInfo.FileMinorPart == 0 ||
              versionInfo.FileMajorPart == 6 && versionInfo.FileMinorPart == 1) {
            lblSupported.Text = "[部分支持]";
            lblSupported.ForeColor = Theme.Current.InfoColor;
          }
          else {
            var lastModified = File.GetLastWriteTime(wrapperIniLastPath);
            if (lastModified > wrapperIniLastChecked) {
              // the ini may be locked while it is written: the previous result is kept and it is read again on the next tick
              try {
                var iniContent = File.ReadAllText(wrapperIniLastPath);
                wrapperIniLastSupported = iniContent.Contains("[" + Wrapper.GetVersionString(versionInfo) + "]");
                wrapperIniLastChecked = lastModified;
              }
              catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
              }
            }
            if (wrapperIniLastSupported) {
              lblSupported.Text = "[完全支持]";
              lblSupported.ForeColor = Theme.Current.MessageColor;
              return;
            }
          }
          lblSupported.Text = "[不支持]";
          lblSupported.ForeColor = Theme.Current.WarnColor;
        }
        else if (!checkSupported.HasValue) {
          lblSupported.Text = "[支持]";
          lblSupported.ForeColor = Theme.Current.MessageColor;
        }
      }
    }

    private void addUserToolStripMenuItem_Click(object sender, EventArgs e) {
      try {
        SetControlsState(false);
        addUserToolStripMenuItem.Enabled = false;
        if (InputForm.GetValue(AppTitle, "请输入“用户名”：", out var userName) == DialogResult.OK) {
          using (var usersManager = new LocalUsersManager(logger)) {
            if (usersManager.GetRemoteDesktopUsers().Any(u => u.Equals(userName, StringComparison.OrdinalIgnoreCase))) {
              MessageBox.Show($"用户“{userName}”已经是“Remote Desktop Users”组的成员。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else {
              // the password of an existing user is kept: only a new user gets the one entered here
              var user = usersManager.FindUser(userName);
              if (user == null) {
                if (InputForm.GetValue(AppTitle, "请输入“密码”：", out var password, true) != DialogResult.OK)
                  return;
                user = usersManager.CreateUser(userName, password);
              }
              usersManager.EnsureUserInRemoteDesktopUsers(user);
              MessageBox.Show($"用户“{user.Name}”是“Remote Desktop Users”组的成员。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
          }
        }
      }
      catch (Exception ex) {
        logger.Log(ex.Message, Logger.StateKind.Error);
        MessageBox.Show(ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
      }
      finally {
        SetControlsState(true);
        addUserToolStripMenuItem.Enabled = true;
      }
    }

    private void fixMSUserMenuItem_Click(object sender, EventArgs e) {
      try {
        SetControlsState(false);
        fixMSUserMenuItem.Enabled = false;
        if (InputForm.GetValue(AppTitle, "输入 Microsoft 账户的“用户名”：", out var userName) == DialogResult.OK) {
          var process = Process.Start("runAs", $"/u:{userName} \"{Updater.CurrentFileLocation}\"");
          if (process != null) {
            if (!process.WaitForExit(60000)) {
              process.Kill();
              MessageBox.Show("未在规定时间内输入密码。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
              return;
            }
            if (process.ExitCode == 0) {
              MessageBox.Show("操作已成功完成！", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
              return;
            }
          }
          MessageBox.Show("操作未能完成，请稍后重试。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
      }
      catch (Exception ex) {
        logger.Log(ex.Message, Logger.StateKind.Error);
        MessageBox.Show(ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
      }
      finally {
        SetControlsState(true);
        fixMSUserMenuItem.Enabled = true;
      }
    }

    private void manageUsersToolStripMenuItem_Click(object sender, EventArgs e) {
      Process.Start("lusrmgr.msc");
    }

    private void manageUsersoldToolStripMenuItem_Click(object sender, EventArgs e) {
      Process.Start("netplwiz");
      //Process.Start("control", "userpasswords2");
    }

    private void btnTest_Click(object sender, EventArgs e) {

      var width = Screen.PrimaryScreen.Bounds.Width * 2 / 3;
      var height = Screen.PrimaryScreen.Bounds.Height * 2 / 3;
      var arguments = $"/v:127.0.0.2:{oldPort} /w:{width} /h:{height}";
      if (MessageBox.Show("是否以公共连接方式测试？（密码和位图不会被缓存）", AppTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) {
        arguments += " /public";
      }
      //https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/mstsc
      Process.Start("mstsc.exe", arguments);
    }

    private void btnGenerate_Click(object sender, EventArgs e) {
      try {
        SetControlsState(false);
#if LITEVERSION
        MessageBox.Show("使用 TermWrap 时无需 Ini 文件。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
#else
        wrapper.GenerateIniFile(wrapperIniLastPath, true, (message) =>
          MessageBox.Show(message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
        );
#endif
      }
      finally {
        SetControlsState(true);
      }
    }

    private void btnEditWrapIni_Click(object sender, EventArgs e) {
      try {
        SetControlsState(false);
#if LITEVERSION
        MessageBox.Show("使用 TermWrap 时没有可用的 Ini 文件。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
#else
        if (!File.Exists(wrapperIniLastPath)) {
          MessageBox.Show($"未找到文件“{wrapperIniLastPath}”。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
          return;
        }

        Process.Start(new ProcessStartInfo {
          FileName = wrapperIniLastPath,
          UseShellExecute = true
        });
#endif
      }
      finally {
        SetControlsState(true);
      }
    }

    private void AddToLog(string message, Logger.StateKind state, bool newLine) {
      if (InvokeRequired) {
        Invoke(new Action<string, Logger.StateKind, bool>(AddToLog), message, state, newLine);
        return;
      }

      if (newLine)
        txtLog.AppendLine($"{DateTime.Now:T} - ", Theme.Current.ForegroundColor);
      switch (state) {
        case Logger.StateKind.Error:
          txtLog.AppendLine(message, Theme.Current.WarnColor, false);
          break;
        case Logger.StateKind.Info:
          txtLog.AppendLine(message, Theme.Current.MessageColor, false);
          break;
        default:
          txtLog.AppendLine(message, Theme.Current.ForegroundColor, false);
          break;
      }

      // if (!string.IsNullOrEmpty(_logFileName))
      //   File.AppendAllText(_logFileName, $"{DateTime.Now:T} - {message}\n");
      txtLog.ScrollToCaret();
      // long operations run on the UI thread: only the log is repainted, input is not processed in the middle of them
      txtLog.Update();
    }

    private void btnInstall_Click(object sender, EventArgs e) {

      var operation = btnInstall.Text;
      SetControlsState(false);
      try {
        if (operation == CaptionInstall) {
          wrapper.Install(preferredWrapper, addDefenderExclusion.Value);
          if (showAntivirusWarn.Value) {
            MessageBox.Show($"包装器已安装到文件夹：“{wrapper.WrapperFolderPath}”\n杀毒软件可能拦截或干扰该文件夹。\n请确认该文件夹已加入排除列表！", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
          }
        }
        else {
          wrapper.Uninstall();
        }
      }
      catch (Exception ex) {
        var message = $"操作“{operation}”失败：{ex.Message}";
        logger.Log(message, Logger.StateKind.Error);
        MessageBox.Show(message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
      finally {
        SetControlsState(true);
      }
    }

    private void SetControlsState(bool enabled) {
      refreshTimer.Enabled = enabled;
      if (!enabled) {
        btnInstall.Enabled = installMenuItem.Enabled = uninstallMenuItem.Enabled = false;
        editWrapIniMenuItem.Enabled = btnGenerate.Enabled = generateMenuItem.Enabled = false;
      }
      btnRestartService.Enabled = restartServiceMenuItem.Enabled = enabled;
    }

    private void SavePosition() {
      var bounds = WindowState == FormWindowState.Normal
          ? Bounds
          : RestoreBounds;
      settings.SetValue("Window_X", bounds.X.ToString());
      settings.SetValue("Window_Y", bounds.Y.ToString());
      //settings.SetValue("Window_Width", bounds.Width.ToString());
      settings.SetValue("Window_Height", bounds.Height.ToString());

      //var state = WindowState == FormWindowState.Minimized
      //    ? FormWindowState.Normal
      //    : WindowState;
      //settings.SetValue("Window_State", ((int)state).ToString());
    }

    private void RestorePosition() {
      var x = settings.GetValue("Window_X", -1);
      var y = settings.GetValue("Window_Y", -1);
      var w = Width;// settings.GetValue("Window_Width", -1);
      var h = txtLog.Visible ? Math.Max(settings.GetValue("Window_Height", -1), MinimumSize.Height) : Height;
      bool hasAll = x >= 0 && y >= 0 && w >= 0 && h >= 0;

      Rectangle bounds = new(x, y, w, h);
      bool isVisible = Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds));

      if (hasAll && isVisible) {
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        //var stateValue = settings.GetValue("Window_State", -1);
        //if (stateValue > -1) {
        //  var state = (FormWindowState)stateValue;
        //  if (state != FormWindowState.Minimized) {
        //    WindowState = state;
        //  }
        //}
      }
      else {
        StartPosition = FormStartPosition.CenterScreen;
      }
    }
  }
}
