using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clipr.UI;

/// <summary>Pill selector with a highlight that glides to the chosen option.</summary>
public sealed class Segmented : Border
{
    private readonly UniformGrid _items = new() { Rows = 1 };
    private readonly Border _highlight;
    private readonly TranslateTransform _move = new();
    private readonly List<TextBlock> _labels = new();
    private int _selected;

    public event Action<int>? SelectionChanged;

    public Segmented(IEnumerable<string> options, int selected)
    {
        Background = Ui.Brush("Surface2");
        CornerRadius = new CornerRadius(11);
        Padding = new Thickness(3);
        HorizontalAlignment = HorizontalAlignment.Left;
        _highlight = new Border
        {
            Background = Ui.Brush("Surface3"),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = _move,
        };
        int i = 0;
        foreach (var o in options)
        {
            int index = i++;
            var label = new TextBlock
            {
                Text = o,
                FontSize = 13,
                FontFamily = (FontFamily)Application.Current.Resources["UiFont"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Ui.Brush("SubText"),
            };
            var hit = new Border { Background = Brushes.Transparent, Padding = new Thickness(14, 7, 14, 7), Child = label, Cursor = Cursors.Hand };
            hit.MouseLeftButtonUp += (_, _) => Select(index, true);
            _labels.Add(label);
            _items.Children.Add(hit);
        }
        var grid = new Grid();
        grid.Children.Add(_highlight);
        grid.Children.Add(_items);
        Child = grid;
        _selected = Math.Clamp(selected, 0, _labels.Count - 1);
        SizeChanged += (_, _) => Place(false);
        UpdateLabels();
    }

    public int SelectedIndex => _selected;

    /// <summary>Moves the selection from code (another page changed the value): no sound, no event.</summary>
    public void SetSelected(int index)
    {
        index = Math.Clamp(index, 0, _labels.Count - 1);
        if (index == _selected) return;
        _selected = index;
        Place(true);
        UpdateLabels();
    }

    private void Select(int index, bool user)
    {
        if (index == _selected) return;
        _selected = index;
        if (user) Sounds.Play(Sfx.Click);
        Place(true);
        UpdateLabels();
        SelectionChanged?.Invoke(index);
    }

    private void Place(bool animate)
    {
        if (_labels.Count == 0 || _items.ActualWidth <= 0) return;
        double w = _items.ActualWidth / _labels.Count;
        _highlight.Width = w;
        double x = w * _selected;
        if (animate)
            Ui.Animate(_move, TranslateTransform.XProperty, x, 320, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 });
        else
        {
            _move.BeginAnimation(TranslateTransform.XProperty, null);
            _move.X = x;
        }
    }

    private void UpdateLabels()
    {
        for (int i = 0; i < _labels.Count; i++)
        {
            _labels[i].Foreground = i == _selected ? Ui.Brush("Text") : Ui.Brush("SubText");
            _labels[i].FontWeight = i == _selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }
}
