// Hallow Torrents 1.16.1 - the Delete key on the Transfers page removes the selected torrent. It opens the same "Remove ...?" dialog
// as the Remove button (focus on Cancel, so a second Delete/Enter never removes by accident); Shift+Delete opens it with "Also move
// its files to the Recycle Bin" already ticked. Never while typing in a box, never on another page, never with nothing selected.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace HallowTorrents
{
    public partial class MainWindow
    {
        // What the key does: null = nothing, false = ask to remove, true = ask to remove with its files pre-ticked
        public static bool? DeleteKeyAction(Key key, ModifierKeys mods, string page, bool hasSelection, bool typing)
        {
            if (key != Key.Delete || typing || page != "transfers" || !hasSelection) return null;
            if ((mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0) return null;
            return (mods & ModifierKeys.Shift) != 0;
        }

        void OnDeleteKey(object sender, KeyEventArgs e)
        {
            var typing = Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox || Keyboard.FocusedElement is ComboBox;
            var a = DeleteKeyAction(e.Key, Keyboard.Modifiers, page, selected != null, typing);
            if (a == null) return;
            var v = c.Views(false).FirstOrDefault(x => x.Id == selected);
            if (v == null) return;
            e.Handled = true;
            AskRemove(v, a.Value);
        }

        void AskRemove(TorrentView v, bool files)
        {
            var w = Dialogs.RemoveWindow(v.Name, del =>
            {
                if (del == null || c.SnapMode) return;
                c.Core.Remove(v.Id, del.Value).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { selected = null; Say(t.Result ?? "Removed " + v.Name + "."); RefreshTransfers(); BuildDetails(); })));
            }, files);
            Dialogs.Own(w, this); w.ShowDialog();
        }
    }
}
