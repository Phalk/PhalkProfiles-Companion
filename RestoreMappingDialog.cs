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
            var instructions = new Label { Dock = DockStyle.Top, Height = 68, Padding = new Padding(10), Text = "Confira onde cada save será restaurado. Para mudar um local, selecione a linha e clique em Alterar local. Os caminhos relativos do backup são preservados dentro das pastas escolhidas." };
            list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false };
            list.Columns.Add("Save no backup", 310); list.Columns.Add("Novo local neste PC", 570); list.Columns.Add("Tipo", 100);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8) };
            var change = new Button { Text = "Alterar local...", AutoSize = true };
            var reset = new Button { Text = "Usar local padrão", AutoSize = true };
            var confirm = new Button { Text = "Revisar arquivos", AutoSize = true };
            var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
            change.Click += delegate { ChangeSelected(); };
            reset.Click += delegate { var entry = Selected(); if (entry == null) return; Changes[entry.Id] = null; RefreshRows(entry.Id); };
            confirm.Click += delegate {
                try {
                    foreach (var entry in manifest.Profile.Entries) manager.Resolve(game, entry, Changes);
                    DialogResult = DialogResult.OK; Close();
                } catch (Exception ex) { Localization.Show(this, "Selecione um local válido para cada save.\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            buttons.Controls.Add(change); buttons.Controls.Add(reset); buttons.Controls.Add(confirm); buttons.Controls.Add(cancel);
            Controls.Add(list); Controls.Add(buttons); Controls.Add(instructions); CancelButton = cancel;
            AppTheme.Apply(this); Localization.Apply(this); RefreshRows(null);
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
            using (var dialog = new Form { Text = "Confirmar restauração", Width = 950, Height = 550, StartPosition = FormStartPosition.CenterParent }) {
                var description = new Label { Dock = DockStyle.Top, Height = 65, Padding = new Padding(10), Text = "Confira os arquivos abaixo e feche o jogo antes de continuar. Os arquivos atuais serão copiados para uma pasta de segurança antes da restauração." };
                var files = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true }; files.Items.AddRange(destinations.ToArray());
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8) };
                var ok = new Button { Text = "Restaurar arquivos", AutoSize = true, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
                buttons.Controls.Add(ok); buttons.Controls.Add(cancel); dialog.Controls.Add(files); dialog.Controls.Add(buttons); dialog.Controls.Add(description); dialog.CancelButton = cancel; AppTheme.Apply(dialog); Localization.Apply(dialog);
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }
}
