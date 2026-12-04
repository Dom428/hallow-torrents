// Hallow Torrents 1.16.1 - the Delete key rule (DeleteKey1161.cs): only on Transfers, only with a torrent selected, never while typing.
using System.Windows.Input;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        static void DeleteKey1161()
        {
            Ok(MainWindow.DeleteKeyAction(Key.Delete, ModifierKeys.None, "transfers", true, false) == false, "1.16.1 Delete asks to remove the selected torrent (files box unticked)");
            Ok(MainWindow.DeleteKeyAction(Key.Delete, ModifierKeys.Shift, "transfers", true, false) == true, "1.16.1 Shift+Delete asks with 'its files too' ticked");
            Ok(MainWindow.DeleteKeyAction(Key.Delete, ModifierKeys.None, "transfers", false, false) == null, "1.16.1 Delete with nothing selected does nothing");
            Ok(MainWindow.DeleteKeyAction(Key.Delete, ModifierKeys.None, "transfers", true, true) == null, "1.16.1 Delete while typing in a box edits the text");
            Ok(MainWindow.DeleteKeyAction(Key.Delete, ModifierKeys.None, "search", true, false) == null, "1.16.1 Delete on another page does nothing");
            Ok(MainWindow.DeleteKeyAction(Key.Delete, ModifierKeys.Control, "transfers", true, false) == null, "1.16.1 Ctrl+Delete does nothing");
            Ok(MainWindow.DeleteKeyAction(Key.Back, ModifierKeys.None, "transfers", true, false) == null, "1.16.1 other keys do nothing");
        }
    }
}
