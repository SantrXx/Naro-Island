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
                control.SetResourceReference(Control.ForegroundProperty, "AccentInk");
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

        public static Button Primary(string label, Action run)
        {
            var button = Button(label, run);
            button.Template = (ControlTemplate)Application.Current.FindResource("PrimaryAction");
            button.Foreground = Brushes.Black;
            button.FontWeight = FontWeights.SemiBold;
            button.MinHeight = 33;
            return button;
        }

        public static Button Tab(string glyph, string label, bool selected, Action run)
        {
            var tab = Button(label, run);
            tab.Template = (ControlTemplate)Application.Current.FindResource("PageTab");
            tab.Margin = new Thickness(0);
            tab.Height = 34;
            tab.Background = Brushes.Transparent;
            tab.BorderBrush = Brushes.Transparent;
            string color = selected ? "OnAccent" : "Muted";
            var symbol = Surface.Glyph(glyph, color, 17);
            symbol.Margin = new Thickness(0, 0, 7, 0);
            var caption = Text(label, 13, color, true);
            caption.TextWrapping = TextWrapping.NoWrap;
            tab.Content = new Viewbox { StretchDirection=StretchDirection.DownOnly, Margin=new Thickness(3,0,3,0),
                Child = new StackPanel { Orientation=Orientation.Horizontal, Children={ symbol, caption } } };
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
                Background = Brush("Card"), CornerRadius = new CornerRadius(19),
                BorderBrush=Brushes.Transparent, BorderThickness=new Thickness(1),
                Padding = new Thickness(padding-1, Math.Min(12,padding)-1, padding-1, Math.Max(4,padding-7)), Margin = (Thickness)Application.Current.FindResource("GroupGap"),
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
                button.Padding=new Thickness(2,5,2,5);
                bool selected=button.ReadLocalValue(Control.BackgroundProperty)!=DependencyProperty.UnsetValue;
                button.Background=selected ? Brush("Raised") : Brushes.Transparent;
                button.Content = new Viewbox { StretchDirection=StretchDirection.DownOnly,
                    Child = Text((string)button.Content,13,selected?"Ink":"Muted",selected) };
            }
            var grid=new UniformGrid { Columns=buttons.Length };
            foreach(var button in buttons) grid.Children.Add(button);
            grid.Margin=new Thickness(0,0,0,10);
            return grid;
        }

        public static UniformGrid Tiles(int columns, params UIElement[] elements)
        {
            var panel = new UniformGrid { Columns = columns };
            foreach (UIElement element in elements) panel.Children.Add(element);
            if(columns<=4 && elements.Length == columns && elements.All(e => e is Button))
            {
                for (int i=0; i<columns; i++)
                    ((Button)elements[i]).Margin = new Thickness(i==0?0:3,0,i==columns-1?0:3,6);
            }
            if(columns==2 && elements.Length==2 && elements[0] is Border && elements[1] is Border){
                ((Border)elements[0]).Margin=new Thickness(0,0,4,8);
                ((Border)elements[1]).Margin=new Thickness(4,0,0,8);
            }
            return panel;
        }

        public static DockPanel Caption(string glyph,string title){
            var row=new DockPanel{Margin=new Thickness(0,0,0,10)};
            var icon=Surface.Glyph(glyph,"KeyInk",19);
            icon.Margin=new Thickness(1,0,8,0);
            row.Children.Add(icon);
            var label=Text(title,15,"Ink",true);
            label.VerticalAlignment=VerticalAlignment.Center;
            row.Children.Add(label);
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
