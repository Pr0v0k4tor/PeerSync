using System.Collections.Specialized;
using System.Windows.Controls;
using PeerSync.ViewModels;

namespace PeerSync.Views;

public partial class ChatView : UserControl
{
    public ChatView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            // прокручивание вниз если новое сообщение
            if (e.NewValue is ChatViewModel vm)
                ((INotifyCollectionChanged)vm.Messages).CollectionChanged += (_, _) => Scroll.ScrollToEnd();
        };
    }
}
