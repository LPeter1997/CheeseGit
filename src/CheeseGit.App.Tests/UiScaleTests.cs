using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CheeseGit.App.Services;
using CheeseGit.App.ViewModels;

namespace CheeseGit.App.Tests;

/// <summary>The UI zoom: a setting and Ctrl+plus / minus / 0, applied live to the window and its popups.</summary>
public class UiScaleTests
{
    private static double Scale(Visual visual) => visual switch
    {
        LayoutTransformControl { LayoutTransform: ScaleTransform s } => s.ScaleX,
        _ => 1,
    };

    [AvaloniaFact]
    public void Keyboard_steps_through_the_choices_and_is_saved()
    {
        var settings = new AppSettings();
        var main = AppHarness.CreateMain(settings);
        var window = new MainWindow { Width = 1000, Height = 700, DataContext = main };
        window.Show();
        try
        {
            var root = window.FindControl<LayoutTransformControl>("ScaleRoot")!;
            Assert.Equal(1, Scale(root));

            window.KeyPressQwerty(PhysicalKey.Equal, RawInputModifiers.Control);
            window.KeyPressQwerty(PhysicalKey.Equal, RawInputModifiers.Control);
            Assert.Equal(125, main.UiScale);
            Assert.Equal(125, settings.UiScale);
            Assert.Equal(1.25, Scale(root));

            for (var i = 0; i < 10; i++) window.KeyPressQwerty(PhysicalKey.Minus, RawInputModifiers.Control);
            Assert.Equal(80, main.UiScale);

            window.KeyPressQwerty(PhysicalKey.Digit0, RawInputModifiers.Control);
            Assert.Equal(100, main.UiScale);
            Assert.Equal(1, Scale(root));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_settings_dialog_applies_it_live_and_follows_the_keyboard()
    {
        var settings = new AppSettings { UiScale = 150 };
        var main = AppHarness.CreateMain(settings);
        var window = new MainWindow { Width = 1000, Height = 700, DataContext = main };
        window.Show();
        try
        {
            var root = window.FindControl<LayoutTransformControl>("ScaleRoot")!;
            Assert.Equal(1.5, Scale(root));

            main.ShowSettingsCommand.Execute(null);
            var dialog = Assert.IsType<SettingsDialogViewModel>(main.Dialog);
            Assert.Equal("150%", dialog.UiScale);

            dialog.UiScale = "110%";
            Assert.Equal(110, settings.UiScale);
            Assert.Equal(1.1, Scale(root));

            window.KeyPressQwerty(PhysicalKey.Equal, RawInputModifiers.Control);
            Assert.Equal("125%", dialog.UiScale);
            Assert.Equal(125, settings.UiScale);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_hand_edited_value_snaps_to_the_nearest_choice()
    {
        Assert.Equal(125, AppHarness.CreateMain(new AppSettings { UiScale = 130 }).UiScale);
        Assert.Equal(80, AppHarness.CreateMain(new AppSettings { UiScale = 0 }).UiScale);
        Assert.Equal(200, AppHarness.CreateMain(new AppSettings { UiScale = 900 }).UiScale);
    }

    /// <summary>Flyouts, menus and tooltips are separate windows: only <c>Popup.InheritsTransform</c> (App.axaml) scales them.</summary>
    [AvaloniaFact]
    public void Popups_take_the_zoom_of_the_window()
    {
        var main = AppHarness.CreateMain(new AppSettings { UiScale = 150 });
        var window = new MainWindow { Width = 1000, Height = 700, DataContext = main };
        window.Show();
        var button = window.FindControl<Button>("OptionsButton")!;
        var tip = new ToolTip { Content = "zoomed" };
        ToolTip.SetTip(button, tip);
        try
        {
            ToolTip.SetIsOpen(button, true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1.5, HostScale(tip), 3);

            button.Flyout!.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            var menu = Assert.Single(((MenuFlyout)button.Flyout).Items.OfType<MenuItem>().Take(1));
            Assert.Equal(1.5, HostScale(menu), 3);
        }
        finally
        {
            ToolTip.SetIsOpen(button, false);
            button.Flyout?.Hide();
            window.Close();
        }
    }

    /// <summary>How much the popup content is scaled on its window (a PopupRoot or, with overlay popups, the main window).</summary>
    private static double HostScale(Visual content)
    {
        var root = TopLevel.GetTopLevel(content) ?? throw new Xunit.Sdk.XunitException($"{content} is not shown");
        return content.TransformToVisual(root)!.Value.M11;
    }
}
