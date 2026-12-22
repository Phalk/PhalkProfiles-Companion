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
            var confirm = AppTheme.Button("Restore", true); confirm.MinimumSize = new Size(145, 42); confirm.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            var cancel = AppTheme.Button("Cancelar"); cancel.DialogResult = DialogResult.Cancel;
            confirm.Click += delegate {
                try {
                    foreach (var entry in manifest.Profile.Entries) manager.Resolve(game, entry, Changes);
                    DialogResult = DialogResult.OK; Close();
                } catch (Exception ex) { Localization.Show(this, "Selecione um local válido para cada save.\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            buttons.Controls.Add(cancel); buttons.Controls.Add(confirm);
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
        public static bool ConfirmFiles(IWin32Window owner, SaveManager manager, Game game, Manifest manifest, IDictionary<string, string> locations, bool showDestinations = false)
        {
            var destinations = new List<string>();
            foreach (var record in manifest.Files) {
                var entry = manifest.Profile.Entries.Single(e => e.Id == record.Entry);
                string path = manager.Resolve(game, entry, locations);
                if (entry.Folder) path = Util.Safe(path, record.Relative);
                else if (!String.IsNullOrEmpty(record.Relative)) throw new InvalidDataException("Caminho de arquivo inválido no backup.");
                destinations.Add((File.Exists(path) ? Localization.Format("Sobrescrever: ", "Overwrite: ") : Localization.Format("Criar: ", "Create: ")) + path);
            }
            using (var dialog = new Form { Text = "Confirmar restauração", Width = showDestinations ? 850 : 500, Height = showDestinations ? 600 : 220, MinimumSize = showDestinations ? new Size(750, 450) : new Size(500, 220), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.Sizable, MaximizeBox = showDestinations, MinimizeBox = false }) {
                var description = new Label { Dock = DockStyle.Top, Height = 58, Padding = new Padding(20, 18, 20, 8), Text = Localization.Format("Restaurar {0} arquivo(s)? O jogo precisa estar fechado. Os arquivos atuais terão cópia de segurança.", "Restore {0} file(s)? The game must be closed. Current files will be backed up.", destinations.Count) };
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 62, Padding = new Padding(12, 8, 12, 8), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = AppTheme.Surface };
                var ok = AppTheme.Button("Restore", true); ok.MinimumSize = new Size(135, 42); ok.DialogResult = DialogResult.OK;
                var cancel = AppTheme.Button("Cancelar"); cancel.DialogResult = DialogResult.Cancel;
                buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
                if (showDestinations) {
                    var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false };
                    list.Columns.Add("Arquivo", 260); list.Columns.Add("Será restaurado em", 540);
                    foreach (var record in manifest.Files) {
                        var entry = manifest.Profile.Entries.Single(e => e.Id == record.Entry);
                        string path = manager.Resolve(game, entry, locations);
                        if (entry.Folder) path = Util.Safe(path, record.Relative);
                        list.Items.Add(new ListViewItem(new[] { Path.GetFileName(path), path }));
                    }
                    dialog.Controls.Add(list);
                }
                dialog.Controls.Add(description); dialog.Controls.Add(buttons); dialog.CancelButton = cancel; AppTheme.Apply(dialog); Localization.Apply(dialog); ok.BackColor = AppTheme.Accent; ok.ForeColor = Color.White; ok.FlatAppearance.BorderColor = AppTheme.Accent;
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }
}
