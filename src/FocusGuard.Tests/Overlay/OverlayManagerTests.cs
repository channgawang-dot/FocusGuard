using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using FluentAssertions;
using FocusGuard.Models;
using FocusGuard.Modules.Overlay;

namespace FocusGuard.Tests.Overlay;

/// <summary>
/// Tests for the verification modal.
/// Property 2: any dismissal action in {Alt+F4, Escape, Click Outside} leaves the modal visible and focused.
/// Property 5: the modal is dismissible iff every task has a reported status (not left as Not Started).
///
/// Manual testing with actual games is NOT automated here. A running game cannot be driven reliably
/// from this suite, and these tests must not launch one. Checklist for a person:
/// - Borderless windowed game and exclusive fullscreen game.
/// - Modal appears above the game and stays topmost.
/// - Alt+F4, Escape, and clicking outside do not dismiss it, and it cannot be dragged or minimized.
/// - It dismisses only after every task has a reported status.
/// See also tasks.md section 8.3.
/// </summary>
public class OverlayManagerTests
{
    #region Property 2: Modal_ResistsDismissal_Actions

    /// <summary>
    /// **Validates: Requirements 3.2, 3.4**
    /// For any dismissal action A in {Alt+F4, Escape, Click Outside}, the modal remains
    /// visible and focused. That holds whether or not the tasks have been reported,
    /// because those actions are not the progress-report submit path.
    /// </summary>
    [Theory]
    [MemberData(nameof(DismissalActions))]
    public void Modal_ResistsDismissal_Actions(ModalDismissalAction action, bool allTasksReported)
    {
        RunOnSta(() =>
        {
            using var modal = new VerificationModalForm();

            modal.FormBorderStyle.Should().Be(FormBorderStyle.None);
            modal.ControlBox.Should().BeFalse();
            modal.MinimizeBox.Should().BeFalse();
            modal.MaximizeBox.Should().BeFalse();
            modal.KeyPreview.Should().BeTrue();
            modal.TopMost.Should().BeTrue();
            modal.ShowInTaskbar.Should().BeFalse();

            modal.SetTasks(new List<TaskItem>
            {
                new()
                {
                    Id = 1,
                    Name = "Stay on task",
                    CurrentStatus = allTasksReported
                        ? TaskProgressStatus.Completed
                        : TaskProgressStatus.NotStarted
                }
            });
            modal.CanDismiss.Should().Be(allTasksReported);

            var reportCompleted = false;
            modal.ProgressReportCompleted += (_, _) => reportCompleted = true;

            ShowOffscreen(modal);
            modal.Visible.Should().BeTrue();
            modal.IsFocused.Should().BeTrue();

            modal.ApplyDismissalAction(action).Should().BeTrue(
                "{0} must not dismiss the modal (allTasksReported={1})", action, allTasksReported);
            modal.ApplyDismissalAction(action).Should().BeTrue(
                "repeating {0} must not dismiss the modal", action);

            modal.Visible.Should().BeTrue();
            modal.IsDisposed.Should().BeFalse();
            modal.IsFocused.Should().BeTrue();
            modal.WindowState.Should().NotBe(FormWindowState.Minimized);
            reportCompleted.Should().BeFalse("dismissal actions are not progress submission");
        });
    }

    public static IEnumerable<object[]> DismissalActions()
    {
        var actions = new[]
        {
            ModalDismissalAction.AltF4,
            ModalDismissalAction.Escape,
            ModalDismissalAction.ClickOutside
        };

        foreach (var allTasksReported in new[] { false, true })
        {
            foreach (var action in actions)
            {
                yield return new object[] { action, allTasksReported };
            }
        }
    }

    /// <summary>
    /// Manual checklist for a real game session. Not run by this suite.
    /// </summary>
    [Fact(Skip = "Manual test with actual games; not automated. See the checklist on OverlayManagerTests.")]
    public void Manual_Testing_With_Actual_Games()
    {
    }

    #endregion

    #region Property 5: Modal_Dismissible_WhenAllTasksReported

    /// <summary>
    /// **Validates: Requirements 3.5**
    /// For any set of tasks, the modal is dismissible if and only if every task has a
    /// reported status. Not Started means the task was left unreported. An empty set is
    /// vacuously fully reported and therefore dismissible.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReportedStatusAssignments))]
    public void Modal_Dismissible_WhenAllTasksReported(TaskProgressStatus[] statuses)
    {
        var expected = statuses.All(status => status != TaskProgressStatus.NotStarted);

        RunOnSta(() =>
        {
            using var modal = new VerificationModalForm();
            var tasks = statuses.Select((status, index) => new TaskItem
            {
                Id = index + 1,
                Name = $"Task {index + 1}",
                CurrentStatus = status
            }).ToList();

            modal.SetTasks(tasks);
            modal.CanDismiss.Should().Be(expected,
                "statuses [{0}] are dismissible only when none are left Not Started",
                string.Join(", ", statuses));

            if (tasks.Count > 0)
            {
                modal.ReportTaskStatus(tasks[0].Id, TaskProgressStatus.NotStarted);
                modal.CanDismiss.Should().BeFalse(
                    "clearing the first report leaves that task unreported");

                modal.ReportTaskStatus(tasks[0].Id, tasks[0].CurrentStatus);
                modal.CanDismiss.Should().Be(expected);
            }

            ProgressReportEventArgs? completed = null;
            modal.ProgressReportCompleted += (_, args) => completed = args;

            var showBeforeSubmit = expected && statuses.Length == 1;
            if (showBeforeSubmit)
            {
                ShowOffscreen(modal);
                modal.Visible.Should().BeTrue();
            }

            modal.TrySubmitReport();

            if (expected)
            {
                completed.Should().NotBeNull("a fully reported modal must be dismissible");
                completed!.TaskStatuses.Should().HaveCount(statuses.Length);
                for (var i = 0; i < statuses.Length; i++)
                {
                    completed.TaskStatuses[i + 1].Should().Be(statuses[i]);
                }
            }
            else
            {
                completed.Should().BeNull("an unreported task must keep the modal open");
                modal.CanDismiss.Should().BeFalse();
            }

            if (showBeforeSubmit)
            {
                modal.Visible.Should().BeFalse();
                modal.IsFocused.Should().BeFalse();
            }
        });
    }

    public static IEnumerable<object[]> ReportedStatusAssignments()
    {
        var statuses = new[]
        {
            TaskProgressStatus.NotStarted,
            TaskProgressStatus.InProgress,
            TaskProgressStatus.Completed
        };

        yield return new object[] { Array.Empty<TaskProgressStatus>() };

        foreach (var first in statuses)
        {
            yield return new object[] { new[] { first } };
        }

        foreach (var first in statuses)
        {
            foreach (var second in statuses)
            {
                yield return new object[] { new[] { first, second } };
            }
        }

        foreach (var first in statuses)
        {
            foreach (var second in statuses)
            {
                foreach (var third in statuses)
                {
                    yield return new object[] { new[] { first, second, third } };
                }
            }
        }

        yield return new object[]
        {
            new[]
            {
                TaskProgressStatus.Completed,
                TaskProgressStatus.InProgress,
                TaskProgressStatus.Completed,
                TaskProgressStatus.NotStarted
            }
        };

        yield return new object[]
        {
            new[]
            {
                TaskProgressStatus.InProgress,
                TaskProgressStatus.Completed,
                TaskProgressStatus.InProgress,
                TaskProgressStatus.Completed
            }
        };
    }

    #endregion

    private static void ShowOffscreen(VerificationModalForm modal)
    {
        modal.SuppressTopmostForTests = true;
        modal.TopMost = false;
        modal.WindowState = FormWindowState.Normal;
        modal.StartPosition = FormStartPosition.Manual;
        modal.Opacity = 0;
        modal.ShowInTaskbar = false;
        modal.Bounds = new Rectangle(-2000, -2000, 10, 10);
        modal.Show();
        Application.DoEvents();

        if (modal.WindowState != FormWindowState.Normal)
        {
            modal.WindowState = FormWindowState.Normal;
            modal.Bounds = new Rectangle(-2000, -2000, 10, 10);
        }
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        if (!thread.Join(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("Overlay UI test timed out on the STA thread.");
        }

        if (failure != null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
