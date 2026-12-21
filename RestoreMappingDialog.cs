using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PlayniteCloudSaves;

namespace PhalkProfilesStandalone
{
    sealed class RestoreMappingDialog : Form
    {
        readonly SaveManager manager;
        readonly Game game;
        readonly Manifest manifest;
        readonly ListView list;
        public readonly Dictionary<string, string> Changes = new Dictionary<string, string>();

        public RestoreMappingDialog(SaveManager manager, Game game, Manifest manifest)
        {
            this.manager = manager; this.game = game; this.manifest = manifest;
            Text = "Escolher locais de restauração"; Width = 1050; Height = 550; MinimumSize = new Size(750, 400); StartPosition = FormStartPosition.CenterParent;
            var instructions = new Label { Dock = DockStyle.Top, Height = 52, Padding = new Padding(14, 12, 14, 4), Text = "Confira os locais. Altere apenas os que precisam mudar; depois clique em Restore." };
            list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false };
            list.Columns.Add("Save no backup", 310); list.Columns.Add("Novo local neste PC", 570); list.Columns.Add("Tipo", 100);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(12, 8, 12, 8), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = AppTheme.Surface };
            var change = AppTheme.Button("Alterar local...");
            var reset = AppTheme.Button("Usar local padrão");
            var confirm = AppTheme.Button("Restore", true); confirm.MinimumSize = new Size(145, 42); confirm.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            var cancel = AppTheme.Button("Cancelar"); cancel.DialogResult = DialogResult.Cancel;
            change.Click += delegate { ChangeSelected(); };
            reset.Click += delegate { var entry = Selected(); if (entry == null) return; Changes[entry.Id] = null; RefreshRows(entry.Id); };
            confirm.Click += delegate {
                try {
                    foreach (var entry in manifest.Profile.Entries) manager.Resolve(game, entry, Changes);
                    DialogResult = DialogResult.OK; Close();
                } catch (Exception ex) { Localization.Show(this, "Selecione um local válido para cada save.\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            buttons.Controls.Add(cancel); buttons.Controls.Add(confirm); buttons.Controls.Add(reset); buttons.Controls.Add(change);
            Controls.Add(list); Controls.Add(buttons); Controls.Add(instructions); CancelButton = cancel;
            AppTheme.Apply(this); Localization.Apply(this); confirm.BackColor = AppTheme.Accent; confirm.ForeColor = Color.White; confirm.FlatAppearance.BorderColor = AppTheme.Accent; RefreshRows(null);
        }
        SaveEntry Selected()
        {
            if (list.SelectedItems.Count == 0) { Localization.Show(this, "Selecione um save na lista.", Text); return null; }
            return (SaveEntry)list.SelectedItems[0].Tag;
        }
        void RefreshRows(string selectedId)
        {
            list.BeginUpdate(); list.Items.Clear();
            foreach (var entry in manifest.Profile.Entries) {
                string destination;
                try { destination = manager.Resolve(game, entry, Changes); }
                catch { destination = Localization.T("<selecione um local>"); }
                var row = new ListViewItem(new[] { "{" + entry.Root + "} " + entry.Relative, destination, Localization.T(entry.Folder ? "Pasta" : "Arquivo") }); row.Tag = entry;
                list.Items.Add(row); if (entry.Id == selectedId) row.Selected = true;
            }
            list.EndUpdate();
        }
        void ChangeSelected()
        {
            var entry = Selected(); if (entry == null) return;
            string current; try { current = manager.Resolve(game, entry, Changes); } catch { current = ""; }
            if (entry.Folder) {
                using (var picker = new FolderBrowserDialog { Description = Localization.T("Selecione a pasta onde os arquivos deste save serão restaurados."), SelectedPath = Directory.Exists(current) ? current : "" }) {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    Changes[entry.Id] = picker.SelectedPath;
                }
            } else {
                string name = Path.GetFileName(current);
                if (String.IsNullOrEmpty(name)) name = Path.GetFileName(entry.Relative);
                using (var picker = new SaveFileDialog { Title = Localization.T("Escolha o novo local e nome do arquivo de save"), FileName = name, CheckPathExists = true, OverwritePrompt = false, AddExtension = false }) {
                    string parent = String.IsNullOrEmpty(current) ? null : Path.GetDirectoryName(current);
                    if (!String.IsNullOrEmpty(parent) && Directory.Exists(parent)) picker.InitialDirectory = parent;
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    Changes[entry.Id] = picker.FileName;
                }
            }
            RefreshRows(entry.Id);
        }
        public static bool ConfirmFiles(IWin32Window owner, SaveManager manager, Game game, Manifest manifest, IDictionary<string, string> locations)
        {
            var destinations = new List<string>();
            foreach (var record in manifest.Files) {
                var entry = manifest.Profile.Entries.Single(e => e.Id == record.Entry);
                string path = manager.Resolve(game, entry, locations);
                if (entry.Folder) path = Util.Safe(path, record.Relative);
                else if (!String.IsNullOrEmpty(record.Relative)) throw new InvalidDataException("Caminho de arquivo inválido no backup.");
                destinations.Add((File.Exists(path) ? Localization.Format("Sobrescrever: ", "Overwrite: ") : Localization.Format("Criar: ", "Create: ")) + path);
            }
            using (var dialog = new Form { Text = "Confirmar restauração", Width = 500, Height = 220, MinimumSize = new Size(500, 220), MaximumSize = new Size(500, 220), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false }) {
                var description = new Label { Dock = DockStyle.Fill, Padding = new Padding(20, 18, 20, 8), Text = Localization.Format("Restaurar {0} arquivo(s)? O jogo precisa estar fechado. Os arquivos atuais terão cópia de segurança.", "Restore {0} file(s)? The game must be closed. Current files will be backed up.", destinations.Count) };
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(12, 8, 12, 8), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = AppTheme.Surface };
                var ok = AppTheme.Button("Restore", true); ok.MinimumSize = new Size(135, 42); ok.DialogResult = DialogResult.OK;
                var cancel = AppTheme.Button("Cancelar"); cancel.DialogResult = DialogResult.Cancel;
                buttons.Controls.Add(cancel); buttons.Controls.Add(ok); dialog.Controls.Add(description); dialog.Controls.Add(buttons); dialog.CancelButton = cancel; AppTheme.Apply(dialog); Localization.Apply(dialog); ok.BackColor = AppTheme.Accent; ok.ForeColor = Color.White; ok.FlatAppearance.BorderColor = AppTheme.Accent;
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }
}
