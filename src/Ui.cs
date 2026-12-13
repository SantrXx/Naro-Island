using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Naro
{
    internal static class Ui
    {
        public static Brush Brush(string name) { return (Brush)Application.Current.FindResource(name); }

        public static TextBlock Text(string text, double size = 13, string color = "Ink", bool strong = false)
        {
            var label = new TextBlock { Text = text, FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal };
            label.SetResourceReference(TextBlock.ForegroundProperty, color);
            return label;
        }

        public static TextBlock Icon(string glyph, string color = "Accent", double size = 17)
        {
            var icon = Text(glyph, size, color);
            icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
            icon.TextWrapping = TextWrapping.NoWrap;
            icon.VerticalAlignment = VerticalAlignment.Center;
            return icon;
        }

        public static Button Button(string title, Action run, bool accent = false)
        {
            var control = new Button { Content = title, Margin = new Thickness(0, 0, 6, 6) };
            AutomationProperties.SetName(control, title);
            if (accent)
            {
                control.SetResourceReference(Control.BorderBrushProperty, "AccentEdge");
                control.SetResourceReference(Control.ForegroundProperty, "Accent");
                control.SetResourceReference(Control.BackgroundProperty, "AccentSurface");
            }
            control.Click += (sender, args) => run();
            return control;
        }

        public static Button ForSelection(ListBox list, Button action)
        {
            action.IsEnabled = list.SelectedIndex >= 0;
            list.SelectionChanged += (s, e) => action.IsEnabled = list.SelectedIndex >= 0;
            return action;
        }

        public static Button IconButton(string glyph, string name, Action run)
        {
            var control = Button(name, run);
            control.Content = Icon(glyph, "Muted", 15);
            control.Width = 35;
            control.Padding = new Thickness(0);
            control.ToolTip = name;
            return control;
        }

        public static Button Tab(string glyph, string label, bool selected, Action run)
        {
            var tab = Button(label, run, selected);
            tab.Margin = new Thickness(1, 0, 1, 0);
            tab.Padding = new Thickness(4, 4, 4, 4);
            tab.MinHeight = 32;
            if (!selected)
            {
                tab.Background = Brushes.Transparent;
                tab.BorderBrush = Brushes.Transparent;
            }
            string color = selected ? "Accent" : "Muted";
            var symbol = Icon(glyph, color, 13);
            symbol.Margin = new Thickness(0, 0, 6, 0);
            var caption = Text(label, 12, selected ? "Accent" : "Ink", selected);
            caption.TextWrapping = TextWrapping.NoWrap;
            tab.Content = Row(symbol, caption);
            return tab;
        }

        public static Button Tile(string glyph, string title, string help, Action run, Action<TextBlock> bindTitle = null)
        {
            var tile = Button(title, run);
            tile.Background = Brush("Card");
            tile.Padding = new Thickness(12, 8, 10, 8);
            tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            tile.MinHeight = 61;
            var row = new DockPanel { LastChildFill = true };
            var icon = new Border
            {
                Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 10, 0),
                Child = Icon(glyph)
            };
            icon.SetResourceReference(Border.BackgroundProperty, "AccentSurface");
            ((TextBlock)icon.Child).HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var label = Text(title, 13, "Ink", true);
            if (bindTitle != null) bindTitle(label);
            copy.Children.Add(label);
            var sub = Text(help, 11, "Muted");
            sub.Margin = new Thickness(0, 4, 0, 0);
            copy.Children.Add(sub);
            row.Children.Add(copy);
            tile.Content = row;
            return tile;
        }

        public static Border Card(UIElement content, int padding = 13)
        {
            return new Border
            {
                Background = Brushes.Black, BorderBrush = Brush("Edge"), BorderThickness = new Thickness(0,1,0,0),
                Padding = new Thickness(4,Math.Min(11,padding),4,4), Margin = (Thickness)Application.Current.FindResource("GroupGap"),
                Child = content
            };
        }

        public static StackPanel Stack(params UIElement[] elements)
        {
            var panel = new StackPanel();
            foreach (UIElement element in elements) panel.Children.Add(element);
            return panel;
        }

        public static WrapPanel Row(params UIElement[] elements)
        {
            var panel = new WrapPanel();
            foreach (UIElement element in elements) panel.Children.Add(element);
            return panel;
        }

        public static UniformGrid Sections(params Button[] buttons)
        {
            foreach(var button in buttons){
                button.Margin=new Thickness(2,0,2,0);
                button.FontSize=12;
                button.Padding=new Thickness(2,5,2,5);
                if(button.ReadLocalValue(Control.BackgroundProperty)==DependencyProperty.UnsetValue)
                    button.Background=Brushes.Transparent;
            }
            var grid=Tiles(buttons.Length,buttons);
            grid.Margin=new Thickness(0,0,0,10);
            return grid;
        }

        public static UniformGrid Tiles(int columns, params UIElement[] elements)
        {
            var panel = new UniformGrid { Columns = columns };
            foreach (UIElement element in elements) panel.Children.Add(element);
            if(columns==2 && elements.Length==2 && elements[0] is Border && elements[1] is Border){
                ((Border)elements[0]).Margin=new Thickness(0,0,4,8);
                ((Border)elements[1]).Margin=new Thickness(4,0,0,8);
            }
            return panel;
        }

        public static DockPanel Caption(string glyph,string title){
            var row=new DockPanel{Margin=new Thickness(0,0,0,10)};
            var icon=Icon(glyph,"Accent",15);icon.Margin=new Thickness(1,0,8,0);
            row.Children.Add(icon);
            row.Children.Add(Text(title,14,"Ink",true));
            return row;
        }

        public static TextBlock Heading(string title, int size = 18)
        {
            var text = Text(title, Math.Min(16,size), "Ink", true);
            text.Margin = new Thickness(0, 0, 0, 8);
            return text;
        }

        public static TextBlock Hint(string message)
        {
            var text = Text(message, 12, "Muted");
            text.Margin = new Thickness(0, 0, 0, 8);
            return text;
        }

        public static TextBox Entry(string value, string name, double width = double.NaN)
        {
            var entry = new TextBox { Text = value ?? "", Width = width, Margin = new Thickness(0, 0, 6, 6) };
            if (!double.IsNaN(width)) entry.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(entry, name);
            return entry;
        }

        public static TextBox Editor(string value, string name, double height)
        {
            var entry = Entry(value, name);
            entry.Height = height;
            entry.AcceptsReturn = true;
            entry.AcceptsTab = true;
            entry.TextWrapping = TextWrapping.Wrap;
            entry.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            return entry;
        }

        public static ListBox List<T>(IEnumerable<T> entries, string name, int maximumHeight = 220)
        {
            var box = new ListBox { ItemsSource = entries.ToArray(), MinHeight = 40, MaxHeight = maximumHeight, Margin = new Thickness(0, 0, 0, 8) };
            box.Tag = name == L.T("notes") ? L.T("start.with.a.title.or.note") :
                name == L.T("stopwatch.laps") ? L.T("laps.will.appear.here") : 
                name == L.T("files.on.the.shelf") ? L.T("the.shelf.is.empty") : name == L.T("scheduled.reminders") ?
                L.T("no.reminders") : L.T("no.entries");
            AutomationProperties.SetName(box, name);
            return box;
        }
    }

}
