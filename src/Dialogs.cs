using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LiteClean
{
    internal sealed class CustomRuleDialog : Form
    {
        private TextBox _txtName;
        private TextBox _txtPath;
        private TextBox _txtPatterns;
        private CheckBox _chkRecursive;
        private NumericUpDown _numMinAge;
        private TextBox _txtDesc;
        private Button _btnOk;
        private Button _btnCancel;

        public CacheRule RuleResult { get; private set; }

        public CustomRuleDialog(CacheRule existing)
        {
            Text = existing == null ? "添加自定义清理规则" : "编辑自定义清理规则";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(500, 310);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            BuildUi();

            if (existing != null)
            {
                RuleResult = existing;
                _txtName.Text = existing.Name;
                _txtPath.Text = string.Join(";", existing.Paths.ToArray());
                _txtPatterns.Text = existing.Patterns;
                _chkRecursive.Checked = existing.Recursive;
                _numMinAge.Value = Math.Min(3650, Math.Max(0, existing.MinAgeDays));
                _txtDesc.Text = existing.Description;
            }
            else
            {
                RuleResult = new CacheRule();
                RuleResult.Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                RuleResult.Category = CacheCategory.Custom;
                RuleResult.Kind = RuleKind.DirectoryPaths;
                RuleResult.Enabled = true;
                _txtPatterns.Text = "*";
                _chkRecursive.Checked = true;
            }
        }

        private void BuildUi()
        {
            Label lblName = new Label();
            lblName.Text = "规则名称:";
            lblName.Location = new Point(16, 18);
            lblName.Size = new Size(80, 22);

            _txtName = new TextBox();
            _txtName.Location = new Point(102, 15);
            _txtName.Size = new Size(376, 24);

            Label lblPath = new Label();
            lblPath.Text = "目标目录:";
            lblPath.Location = new Point(16, 54);
            lblPath.Size = new Size(80, 22);

            _txtPath = new TextBox();
            _txtPath.Location = new Point(102, 51);
            _txtPath.Size = new Size(292, 24);

            Button btnBrowse = new Button();
            btnBrowse.Text = "浏览...";
            btnBrowse.Location = new Point(400, 50);
            btnBrowse.Size = new Size(78, 26);
            btnBrowse.Click += OnBrowseClick;

            Label lblTip = new Label();
            lblTip.Text = "多个目录可用 ; 分隔（支持环境变量如 %LOCALAPPDATA%\\MyApp\\Cache）";
            lblTip.ForeColor = Color.DimGray;
            lblTip.Location = new Point(102, 79);
            lblTip.Size = new Size(376, 18);

            Label lblPat = new Label();
            lblPat.Text = "文件通配符:";
            lblPat.Location = new Point(16, 108);
            lblPat.Size = new Size(80, 22);

            _txtPatterns = new TextBox();
            _txtPatterns.Location = new Point(102, 105);
            _txtPatterns.Size = new Size(180, 24);

            Label lblPatTip = new Label();
            lblPatTip.Text = "例如 * 或 *.tmp;*.log";
            lblPatTip.ForeColor = Color.DimGray;
            lblPatTip.Location = new Point(290, 108);
            lblPatTip.Size = new Size(188, 22);

            _chkRecursive = new CheckBox();
            _chkRecursive.Text = "包含子目录并自动清理空子目录";
            _chkRecursive.Location = new Point(102, 140);
            _chkRecursive.Size = new Size(260, 24);

            Label lblAge = new Label();
            lblAge.Text = "仅删超过(天):";
            lblAge.Location = new Point(16, 174);
            lblAge.Size = new Size(84, 22);

            _numMinAge = new NumericUpDown();
            _numMinAge.Location = new Point(102, 171);
            _numMinAge.Size = new Size(80, 24);
            _numMinAge.Minimum = 0;
            _numMinAge.Maximum = 3650;

            Label lblAgeTip = new Label();
            lblAgeTip.Text = "0 表示不限制天数（直接清理所有匹配缓存）";
            lblAgeTip.ForeColor = Color.DimGray;
            lblAgeTip.Location = new Point(190, 174);
            lblAgeTip.Size = new Size(288, 22);

            Label lblDesc = new Label();
            lblDesc.Text = "备注说明:";
            lblDesc.Location = new Point(16, 208);
            lblDesc.Size = new Size(80, 22);

            _txtDesc = new TextBox();
            _txtDesc.Location = new Point(102, 205);
            _txtDesc.Size = new Size(376, 24);

            _btnOk = new Button();
            _btnOk.Text = "保存规则";
            _btnOk.Location = new Point(298, 256);
            _btnOk.Size = new Size(86, 30);
            _btnOk.Click += OnOkClick;

            _btnCancel = new Button();
            _btnCancel.Text = "取消";
            _btnCancel.DialogResult = DialogResult.Cancel;
            _btnCancel.Location = new Point(392, 256);
            _btnCancel.Size = new Size(86, 30);

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;

            Controls.Add(lblName);
            Controls.Add(_txtName);
            Controls.Add(lblPath);
            Controls.Add(_txtPath);
            Controls.Add(btnBrowse);
            Controls.Add(lblTip);
            Controls.Add(lblPat);
            Controls.Add(_txtPatterns);
            Controls.Add(lblPatTip);
            Controls.Add(_chkRecursive);
            Controls.Add(lblAge);
            Controls.Add(_numMinAge);
            Controls.Add(lblAgeTip);
            Controls.Add(lblDesc);
            Controls.Add(_txtDesc);
            Controls.Add(_btnOk);
            Controls.Add(_btnCancel);
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择要清理缓存的目标文件夹";
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    if (string.IsNullOrEmpty(_txtPath.Text.Trim()))
                    {
                        _txtPath.Text = dlg.SelectedPath;
                    }
                    else
                    {
                        _txtPath.Text = _txtPath.Text.TrimEnd(';') + ";" + dlg.SelectedPath;
                    }
                    if (string.IsNullOrEmpty(_txtName.Text.Trim()))
                    {
                        _txtName.Text = Path.GetFileName(dlg.SelectedPath.TrimEnd('\\')) + " 缓存";
                    }
                }
            }
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            string name = _txtName.Text.Trim();
            string rawPaths = _txtPath.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show(this, "请输入规则名称。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(rawPaths))
            {
                MessageBox.Show(this, "请选择或输入至少一个目标目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string[] parts = rawPaths.Split(new char[] { ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> validPaths = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (string.IsNullOrEmpty(p))
                {
                    continue;
                }
                if (ConfigStore.IsDangerousPath(p))
                {
                    MessageBox.Show(
                        this,
                        "为防止误删重要数据，已禁止添加高危系统/个人根目录:\n" + p,
                        "安全拦截",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error
                    );
                    return;
                }
                validPaths.Add(p);
            }

            if (validPaths.Count == 0)
            {
                MessageBox.Show(this, "没有有效的目标目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            RuleResult.Name = name;
            RuleResult.Paths = validPaths;
            RuleResult.Patterns = string.IsNullOrEmpty(_txtPatterns.Text.Trim()) ? "*" : _txtPatterns.Text.Trim();
            RuleResult.Recursive = _chkRecursive.Checked;
            RuleResult.MinAgeDays = (int)_numMinAge.Value;
            RuleResult.Description = string.IsNullOrEmpty(_txtDesc.Text.Trim()) ? rawPaths : _txtDesc.Text.Trim();
            RuleResult.Category = CacheCategory.Custom;
            RuleResult.Kind = RuleKind.DirectoryPaths;

            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class ExclusionsDialog : Form
    {
        private ListBox _listBox;
        private TextBox _txtInput;
        public List<string> Exclusions { get; private set; }

        public ExclusionsDialog(List<string> current)
        {
            Text = "全局排除白名单";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(500, 340);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            Exclusions = new List<string>();
            if (current != null)
            {
                Exclusions.AddRange(current);
            }

            Label lbl = new Label();
            lbl.Text = "白名单中的目录或路径将永远不会被扫描与清理：";
            lbl.Location = new Point(14, 14);
            lbl.Size = new Size(470, 20);

            _listBox = new ListBox();
            _listBox.Location = new Point(14, 40);
            _listBox.Size = new Size(470, 200);
            for (int i = 0; i < Exclusions.Count; i++)
            {
                _listBox.Items.Add(Exclusions[i]);
            }

            _txtInput = new TextBox();
            _txtInput.Location = new Point(14, 250);
            _txtInput.Size = new Size(304, 24);

            Button btnBrowse = new Button();
            btnBrowse.Text = "浏览...";
            btnBrowse.Location = new Point(324, 249);
            btnBrowse.Size = new Size(76, 26);
            btnBrowse.Click += OnBrowse;

            Button btnAdd = new Button();
            btnAdd.Text = "添加";
            btnAdd.Location = new Point(408, 249);
            btnAdd.Size = new Size(76, 26);
            btnAdd.Click += OnAdd;

            Button btnRemove = new Button();
            btnRemove.Text = "移除选中";
            btnRemove.Location = new Point(14, 290);
            btnRemove.Size = new Size(92, 30);
            btnRemove.Click += OnRemove;

            Button btnOk = new Button();
            btnOk.Text = "保存";
            btnOk.Location = new Point(316, 290);
            btnOk.Size = new Size(80, 30);
            btnOk.Click += OnOk;

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Location = new Point(404, 290);
            btnCancel.Size = new Size(80, 30);

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Controls.Add(lbl);
            Controls.Add(_listBox);
            Controls.Add(_txtInput);
            Controls.Add(btnBrowse);
            Controls.Add(btnAdd);
            Controls.Add(btnRemove);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    _txtInput.Text = dlg.SelectedPath;
                }
            }
        }

        private void OnAdd(object sender, EventArgs e)
        {
            string p = _txtInput.Text.Trim();
            if (string.IsNullOrEmpty(p))
            {
                return;
            }
            for (int i = 0; i < _listBox.Items.Count; i++)
            {
                if (string.Equals(_listBox.Items[i].ToString(), p, StringComparison.OrdinalIgnoreCase))
                {
                    _txtInput.Clear();
                    return;
                }
            }
            _listBox.Items.Add(p);
            _txtInput.Clear();
        }

        private void OnRemove(object sender, EventArgs e)
        {
            if (_listBox.SelectedIndex >= 0)
            {
                _listBox.Items.RemoveAt(_listBox.SelectedIndex);
            }
        }

        private void OnOk(object sender, EventArgs e)
        {
            Exclusions.Clear();
            for (int i = 0; i < _listBox.Items.Count; i++)
            {
                Exclusions.Add(_listBox.Items[i].ToString());
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class HistoryDialog : Form
    {
        private ListView _listView;
        public bool Cleared { get; private set; }

        public HistoryDialog(List<CleanHistoryItem> history)
        {
            Text = "清理记录 (最近 30 条)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 360);
            Font = new Font("Microsoft YaHei UI", 9F);
            ShowInTaskbar = false;

            _listView = new ListView();
            _listView.View = View.Details;
            _listView.FullRowSelect = true;
            _listView.GridLines = true;
            _listView.Location = new Point(12, 12);
            _listView.Size = new Size(616, 292);
            _listView.Columns.Add("时间", 145);
            _listView.Columns.Add("触发方式", 85);
            _listView.Columns.Add("清理范围", 130);
            _listView.Columns.Add("释放空间", 100);
            _listView.Columns.Add("删除/跳过", 120);

            if (history != null)
            {
                for (int i = history.Count - 1; i >= 0; i--)
                {
                    CleanHistoryItem item = history[i];
                    ListViewItem lvi = new ListViewItem(item.TimeText);
                    lvi.SubItems.Add(item.Trigger);
                    lvi.SubItems.Add(item.Scope);
                    lvi.SubItems.Add(ConfigStore.FormatBytes(item.FreedBytes));
                    lvi.SubItems.Add(string.Format("{0} / {1}", item.DeletedFiles, item.SkippedFiles));
                    _listView.Items.Add(lvi);
                }
            }

            Button btnClear = new Button();
            btnClear.Text = "清空记录";
            btnClear.Location = new Point(12, 316);
            btnClear.Size = new Size(92, 30);
            btnClear.Click += delegate
            {
                _listView.Items.Clear();
                Cleared = true;
            };

            Button btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.DialogResult = DialogResult.OK;
            btnClose.Location = new Point(540, 316);
            btnClose.Size = new Size(88, 30);

            AcceptButton = btnClose;
            CancelButton = btnClose;

            Controls.Add(_listView);
            Controls.Add(btnClear);
            Controls.Add(btnClose);
        }
    }
}
