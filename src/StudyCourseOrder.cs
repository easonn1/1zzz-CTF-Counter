using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OneZzz;

public partial class StudyPage
{
    readonly UiPreferences preferences;
    readonly DispatcherTimer hold = new() { Interval = TimeSpan.FromMilliseconds(450) };
    Button? pressedCourse, dropCourse;
    Point pressPoint;
    bool draggingCourse, dropAfter;

    IReadOnlyList<Course> OrderedCourses(IEnumerable<Course>? source = null)
    {
        var ranks = preferences.CourseOrder.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        return (source ?? store.GetCourses()).OrderBy(c => ranks.GetValueOrDefault(c.Id, int.MaxValue)).ToList();
    }
    internal bool MoveCourse(string source, string target, bool after)
    {
        var order = OrderedCourses().Select(c => c.Id).ToList();
        if (source == target || !order.Contains(source) || !order.Contains(target)) return false;
        var previous = order.ToArray(); order.Remove(source); order.Insert(order.IndexOf(target) + (after ? 1 : 0), source);
        if (order.SequenceEqual(previous)) return false;
        preferences.SaveCourseOrder(order); Refresh(); return true;
    }
    void EnableReorder(Button button)
    {
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            CancelCourseDrag(); pressedCourse = button; pressPoint = e.GetPosition(CourseNavigation);
            hold.Interval = TimeSpan.FromMilliseconds(450); hold.Start();
        };
        button.PreviewMouseMove += (_, e) =>
        {
            if (pressedCourse is null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { CancelCourseDrag(); return; }
            if (draggingCourse) UpdateCourseDrag();
            else if ((e.GetPosition(CourseNavigation) - pressPoint).Length > 8) CancelCourseDrag();
        };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!draggingCourse) { CancelCourseDrag(); return; }
            e.Handled = true;
            string? source = pressedCourse?.Tag as string, target = dropCourse?.Tag as string; bool after = dropAfter;
            CancelCourseDrag();
            try { if (source is not null && target is not null && MoveCourse(source, target, after)) Feedback.Text = "课程顺序已保存。"; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Feedback.Text = "顺序未保存：" + ex.Message; }
        };
        button.LostMouseCapture += (_, _) => { if (ReferenceEquals(pressedCourse, button)) CancelCourseDrag(); };
    }
    void CourseHoldTick(object? sender, EventArgs e)
    {
        if (pressedCourse is null || !pressedCourse.IsVisible || Mouse.LeftButton != MouseButtonState.Pressed || !pressedCourse.IsMouseCaptured) { CancelCourseDrag(); return; }
        if (!draggingCourse)
        {
            draggingCourse = true; hold.Interval = TimeSpan.FromMilliseconds(60);
            pressedCourse.Opacity = 0.65; pressedCourse.Cursor = Cursors.SizeNS; Panel.SetZIndex(pressedCourse, 1);
            Feedback.Text = "拖到提示线处松开 · Esc 取消";
        }
        var pointer = Mouse.GetPosition(CourseScroll);
        if (pointer.X >= 0 && pointer.X <= CourseScroll.ActualWidth)
        {
            if (pointer.Y < 24) CourseScroll.ScrollToVerticalOffset(CourseScroll.VerticalOffset - 12);
            else if (pointer.Y > CourseScroll.ActualHeight - 24) CourseScroll.ScrollToVerticalOffset(CourseScroll.VerticalOffset + 12);
        }
        UpdateCourseDrag();
    }
    void UpdateCourseDrag()
    {
        if (pressedCourse is null) return;
        var point = Mouse.GetPosition(CourseNavigation);
        pressedCourse.RenderTransform = new TranslateTransform(0, point.Y - pressPoint.Y);
        ClearDropHint();
        var viewport = Mouse.GetPosition(CourseScroll);
        if (viewport.X < 0 || viewport.X > CourseScroll.ActualWidth || viewport.Y < 0 || viewport.Y > CourseScroll.ActualHeight) return;
        foreach (var candidate in CourseNavigation.Children.OfType<Button>().Where(b => b.Tag is string && b != pressedCourse))
        {
            double top = candidate.TranslatePoint(new Point(), CourseNavigation).Y;
            dropCourse = candidate; dropAfter = point.Y >= top + candidate.ActualHeight / 2;
            if (point.Y < top + candidate.ActualHeight) break;
        }
        if (dropCourse is null) return;
        dropCourse.SetResourceReference(Control.BorderBrushProperty, "ModeProgress");
        dropCourse.BorderThickness = dropAfter ? new(0, 0, 0, 2) : new(0, 2, 0, 0);
    }
    void ClearDropHint()
    {
        if (dropCourse is null) return;
        dropCourse.BorderThickness = new(1);
        dropCourse.SetResourceReference(Control.BorderBrushProperty, (string?)dropCourse.Tag == filteredCourse ? "ModeSelectedLine" : "ModeLine");
        dropCourse = null;
    }
    void CancelCourseDrag()
    {
        hold.Stop(); ClearDropHint(); var button = pressedCourse; bool wasDragging = draggingCourse;
        pressedCourse = null; draggingCourse = false;
        if (button is null) return;
        button.Opacity = 1; button.Cursor = Cursors.Hand; button.RenderTransform = Transform.Identity; Panel.SetZIndex(button, 0);
        if (wasDragging) { button.ReleaseMouseCapture(); Feedback.Text = ""; }
    }
}
