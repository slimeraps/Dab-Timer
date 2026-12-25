using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace DabTimer
{
    internal sealed partial class Dashboard
    {
        private readonly ScaleTransform faceScale = new ScaleTransform();
        private readonly TranslateTransform faceShift = new TranslateTransform();
        private readonly TranslateTransform commandShift = new TranslateTransform();
        private readonly TranslateTransform drawerShift = new TranslateTransform();

        private void InitializeDrawer()
        {
            Find<Grid>("Face").RenderTransform = new TransformGroup { Children = { faceScale, faceShift } };
            Find<Grid>("Commands").RenderTransform = commandShift;
            Find<Border>("Drawer").RenderTransform = drawerShift;
            PositionDrawer(false);
            Click("DrawerToggle", delegate
            {
                if (editing)
                {
                    ShowMessage("Apply or cancel your changes before hiding the editor.");
                    return;
                }
                settings.DrawerOpen = !settings.DrawerOpen;
                if (!settings.DrawerOpen && previewIndex >= 0) StopAudio();
                PositionDrawer(Window.IsVisible && SystemParameters.ClientAreaAnimation);
                Save();
            });
        }

        private void PositionDrawer(bool animate)
        {
            bool open = settings.DrawerOpen;
            var drawer = Find<Border>("Drawer");
            var button = Btn("DrawerToggle");
            string title = (open ? "Hide" : "Show") + " timeline and sounds";
            AutomationProperties.SetName(button, title);
            button.ToolTip = title;
            button.Foreground = Brush(open ? "#6DEACE" : "#D9E1E9");
            Find<Path>("DrawerArrow").Data = Geometry.Parse(open ? "M6,6 L9,9 6,12" : "M8,6 L5,9 8,12");

            // Scale the vectors and type together about the dial center. The open
            // 360 px crop at (254,269) becomes 440 px at (448,292) when closed.
            double scale = open ? 1 : 440.0 / 360;
            double shift = open ? 0 : drawer.Width / 2;
            Move(faceScale, ScaleTransform.ScaleXProperty, scale, animate);
            Move(faceScale, ScaleTransform.ScaleYProperty, scale, animate);
            Move(faceShift, TranslateTransform.XProperty, shift, animate);
            Move(faceShift, TranslateTransform.YProperty, open ? 0 : 23, animate);
            Move(commandShift, TranslateTransform.XProperty, shift, animate);
            Move(commandShift, TranslateTransform.YProperty, open ? 0 : 47, animate);

            drawer.Visibility = Visibility.Visible;
            drawer.IsEnabled = open;
            Move(drawerShift, TranslateTransform.XProperty, open ? 0 : drawer.Width, animate, delegate
            {
                if (!settings.DrawerOpen) drawer.Visibility = Visibility.Collapsed;
            });
        }

        private static void Move(Transform transform, DependencyProperty property, double value,
            bool animate, Action completed = null)
        {
            // Start from the on-screen value if a second click reverses the slide.
            double from = (double)transform.GetValue(property);
            transform.SetValue(property, value);
            if (!animate)
            {
                transform.BeginAnimation(property, null);
                if (completed != null) completed();
                return;
            }
            var slide = new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            if (completed != null) slide.Completed += delegate { completed(); };
            transform.BeginAnimation(property, slide);
        }
    }
}
