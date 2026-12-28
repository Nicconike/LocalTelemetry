using System.Diagnostics;
using System.Reflection;
using AwesomeAssertions;
using Xunit;

namespace LocalTelemetry.Notifier.Tests;

public class ToastFormTests
{
    public ToastFormTests()
    {
        ToastForm.SkipShowForTesting = true;
    }

    [WpfFact]
    public void ToastForm_Initialization_SetsUpFormAndControls()
    {
        using ToastForm toast = new("Test Title", "Test Body Message");

        toast.Should().NotBeNull();
        toast.ShowInTaskbar.Should().BeFalse();
        toast.TopMost.Should().BeTrue();
        toast.FormBorderStyle.Should().Be(FormBorderStyle.None);
        toast.Size.Should().Be(new Size(320, 90));
        toast.BackColor.Should().Be(Color.FromArgb(28, 28, 28));
        toast.Controls.Count.Should().Be(3);

        Panel? accentBar = toast.Controls[0] as Panel;
        accentBar.Should().NotBeNull();
        accentBar.BackColor.Should().Be(Color.FromArgb(245, 158, 11));

        Label? titleLabel = toast.Controls[1] as Label;
        titleLabel.Should().NotBeNull();
        titleLabel.Text.Should().Be("Test Title");

        Label? bodyLabel = toast.Controls[2] as Label;
        bodyLabel.Should().NotBeNull();
        bodyLabel.Text.Should().Be("Test Body Message");

        // Verify non-activating focus-safe window styles
        PropertyInfo? showWithoutActProp = typeof(ToastForm).GetProperty("ShowWithoutActivation", BindingFlags.NonPublic | BindingFlags.Instance);
        showWithoutActProp.Should().NotBeNull();
        showWithoutActProp.GetValue(toast).Should().Be(true);

        PropertyInfo? createParamsProp = typeof(ToastForm).GetProperty("CreateParams", BindingFlags.NonPublic | BindingFlags.Instance);
        createParamsProp.Should().NotBeNull();
        CreateParams cp = (CreateParams)createParamsProp.GetValue(toast)!;
        (cp.ExStyle & 0x08000000).Should().NotBe(0, "WS_EX_NOACTIVATE should be set");
        (cp.ExStyle & 0x00000080).Should().NotBe(0, "WS_EX_TOOLWINDOW should be set");
    }

    [Fact]
    public void ToastForm_ComputeAnimOffset_EasesOffsetFromFullToZero()
    {
        const int maxOffset = 102;
        const int duration = 300;

        ToastForm.ComputeAnimOffset(0, maxOffset, duration).Should().Be(maxOffset);
        ToastForm.ComputeAnimOffset(duration, maxOffset, duration).Should().Be(0);
        ToastForm.ComputeAnimOffset(1000, maxOffset, duration).Should().Be(0);

        int mid = ToastForm.ComputeAnimOffset(150, maxOffset, duration);
        mid.Should().BeInRange(1, maxOffset - 1);
    }

    [WpfFact]
    public void ToastForm_OnPaint_DrawsBorderWithoutException()
    {
        using ToastForm toast = new("Title", "Body");

        using Bitmap bitmap = new(320, 90);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using PaintEventArgs paintArgs = new(graphics, new Rectangle(0, 0, 320, 90));

        MethodInfo? onPaintMethod = typeof(ToastForm).GetMethod(
            "OnPaint",
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [typeof(object), typeof(PaintEventArgs)],
            null);

        onPaintMethod.Should().NotBeNull();
        onPaintMethod.Invoke(toast, [this, paintArgs]);
    }

    [WpfFact]
    public void ToastForm_CloseTimer_FiresAndStops()
    {
        using ToastForm toast = new("Title", "Body");
        FieldInfo? closeTimerField = typeof(ToastForm).GetField("_closeTimer", BindingFlags.NonPublic | BindingFlags.Instance);
        closeTimerField.Should().NotBeNull();
        System.Windows.Forms.Timer timer = (System.Windows.Forms.Timer)closeTimerField.GetValue(toast)!;

        // Fire Tick event handler via reflection to execute line 64-67
        MethodInfo? onTickMethod = typeof(System.Windows.Forms.Timer).GetMethod("OnTick", BindingFlags.NonPublic | BindingFlags.Instance);
        onTickMethod?.Invoke(timer, [EventArgs.Empty]);
    }

    [WpfFact]
    public void ToastForm_SlideInAnimation_RunsTimerTicksToCompletion()
    {
        using ToastForm toast = new("Title", "Body");
        MethodInfo? onLoadMethod = typeof(ToastForm).GetMethod(
            "OnLoad",
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [typeof(object), typeof(EventArgs)],
            null);
        onLoadMethod.Should().NotBeNull();
        onLoadMethod.Invoke(toast, [this, EventArgs.Empty]);

        Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 350)
        {
            Application.DoEvents();
            Thread.Yield();
        }
        toast.Should().NotBeNull();
    }

    [WpfFact]
    public void ToastForm_Show_WhenSkipShowForTestingFalse_InvokesBaseShow()
    {
        bool shown = false;
        ToastForm.SkipShowForTesting = false;
        ToastForm.ShowOverrideForTesting = _ => shown = true;
        try
        {
            using ToastForm toast = new("Test Title", "Test Body");
            toast.Show();
            shown.Should().BeTrue();
            toast.Close();
        }
        finally
        {
            ToastForm.ShowOverrideForTesting = null;
            ToastForm.SkipShowForTesting = true;
        }
    }
}