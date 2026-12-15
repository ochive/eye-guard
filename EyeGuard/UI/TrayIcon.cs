using System.Drawing;
using System.Windows.Forms;
using EyeGuard.Core;

namespace EyeGuard.UI
{
    public class TrayIcon : IDisposable
    {
        private NotifyIcon _notifyIcon = null!;
        private ContextMenuStrip _contextMenu = null!;
        private ToolStripMenuItem _autoStartItem = null!;
        private Icon? _icon;

        public event EventHandler? ShowMainWindow;
        public event EventHandler? ExitApplication;
        public event EventHandler<int>? PostponeRequested;
        public event EventHandler<int>? PauseRequested;
        public event EventHandler? ResumeRequested;
        public event EventHandler? ImmediateRest;
        public event EventHandler<bool>? AutoStartToggleRequested;

        public TrayIcon()
        {
            InitializeTrayIcon();
            InitializeContextMenu();
        }

        private void InitializeTrayIcon()
        {
            _icon = TryLoadApplicationIcon();

            _notifyIcon = new NotifyIcon
            {
                Text = AppSettings.ProductName,
                Icon = _icon ?? SystemIcons.Application,
                Visible = true
            };

            // 双击托盘图标显示主窗口
            _notifyIcon.DoubleClick += (sender, e) => ShowMainWindow?.Invoke(this, EventArgs.Empty);
        }

        private void InitializeContextMenu()
        {
            _contextMenu = new ContextMenuStrip();

            // 添加菜单项
            var showMainWindowItem = _contextMenu.Items.Add("显示主窗口");
            showMainWindowItem.Click += (sender, e) => ShowMainWindow?.Invoke(this, EventArgs.Empty);

            _autoStartItem = new ToolStripMenuItem("开机启动") { CheckOnClick = true };
            _autoStartItem.Click += (sender, e) => AutoStartToggleRequested?.Invoke(this, _autoStartItem.Checked);
            _contextMenu.Items.Add(_autoStartItem);

            _contextMenu.Items.Add(new ToolStripSeparator());

            var pauseItem = new ToolStripMenuItem("暂停提醒");
            pauseItem.DropDownItems.Add("30 分钟", null, (sender, e) => PauseRequested?.Invoke(this, 30));
            pauseItem.DropDownItems.Add("1 小时", null, (sender, e) => PauseRequested?.Invoke(this, 60));
            pauseItem.DropDownItems.Add("2 小时", null, (sender, e) => PauseRequested?.Invoke(this, 120));
            pauseItem.DropDownItems.Add(new ToolStripSeparator());
            pauseItem.DropDownItems.Add("无限期", null, (sender, e) => PauseRequested?.Invoke(this, 0));
            _contextMenu.Items.Add(pauseItem);

            var resumeItem = _contextMenu.Items.Add("恢复提醒");
            resumeItem.Click += (sender, e) => ResumeRequested?.Invoke(this, EventArgs.Empty);

            var postponeItem = new ToolStripMenuItem("推迟休息");
            postponeItem.DropDownItems.Add("5 分钟", null, (sender, e) => PostponeRequested?.Invoke(this, 5));
            postponeItem.DropDownItems.Add("10 分钟", null, (sender, e) => PostponeRequested?.Invoke(this, 10));
            postponeItem.DropDownItems.Add("15 分钟", null, (sender, e) => PostponeRequested?.Invoke(this, 15));
            _contextMenu.Items.Add(postponeItem);

            var immediateRestItem = _contextMenu.Items.Add("立即休息");
            immediateRestItem.Click += (sender, e) => ImmediateRest?.Invoke(this, EventArgs.Empty);

            _contextMenu.Items.Add(new ToolStripSeparator());

            var exitItem = _contextMenu.Items.Add("退出");
            exitItem.Click += (sender, e) => ExitApplication?.Invoke(this, EventArgs.Empty);

            _notifyIcon.ContextMenuStrip = _contextMenu;
        }

        public void UpdateStatus(string status)
        {
            _notifyIcon.Text = $"{AppSettings.ProductName} - {status}";
        }

        public void ShowNotification(string message)
        {
            _notifyIcon.ShowBalloonTip(2000, AppSettings.ProductName, message, ToolTipIcon.Info);
        }

        public void SetAutoStartState(bool enabled)
        {
            _autoStartItem.Checked = enabled;
        }

        public void Dispose()
        {
            _notifyIcon?.Dispose();
            _contextMenu?.Dispose();
            _icon?.Dispose();
        }

        private static Icon? TryLoadApplicationIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath);
            }
            catch
            {
                return null;
            }
        }
    }
}
