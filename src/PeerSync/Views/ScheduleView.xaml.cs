using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PeerSync.ViewModels;

namespace PeerSync.Views;

public partial class ScheduleView : UserControl
{
    public ScheduleView() => InitializeComponent();

    // выбранные даты календаря во ViewModel 
    private void OnDatesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ScheduleViewModel vm) vm.SetSelectedDates(Cal.SelectedDates);
    }

    // Клик по дате, уже при выбранной дате
    private void OnCalendarMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Mouse.Captured is CalendarItem) Mouse.Capture(null);
    }
}
