using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using LocalLeaf.Core;

internal static class WpfUi
{
    public static async Task ClickAsync(Button button)
    {
        if (!button.IsEnabled || button.Visibility != Visibility.Visible)
        {
            throw new InvalidOperationException($"Button unavailable: {button.Name} {button.ToolTip}");
        }

        var peer = new ButtonAutomationPeer(button);
        ((IInvokeProvider)peer).Invoke();
        // WPF queues Invoke at input priority. Wait for the routed click and its bindings.
        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    public static async Task SelectAsync(Window window, Appearance appearance)
    {
        var option = (RadioButton)window.FindName(appearance + "Theme");
        var peer = new RadioButtonAutomationPeer(option);
        ((ISelectionItemProvider)peer).Select();
        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    public static async Task ToggleAsync(CheckBox checkBox)
    {
        var peer = new CheckBoxAutomationPeer(checkBox);
        ((IToggleProvider)peer).Toggle();
        await Dispatcher.Yield(DispatcherPriority.Background);
    }
}
