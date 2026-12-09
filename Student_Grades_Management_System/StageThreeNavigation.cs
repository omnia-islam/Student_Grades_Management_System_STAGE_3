
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Student_Grades_Management_System
{
    /// <summary>Adds the shared Stage 3 navigation entry to existing page sidebars.</summary>
    internal static class StageThreeNavigation
    {
        public static void AddTo(Panel sidebar, Control logoutControl)
        {
            if (sidebar.Controls["btnStageThree"] != null) return;

            var button = new Button
            {
                Name = "btnStageThree",
                Text = "Grade Updates / TCP",
                Size = new Size(Math.Max(150, sidebar.ClientSize.Width - 12), 36),
                Location = new Point(6, Math.Max(8, logoutControl.Top - 95)),
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(111, 139, 119),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };

            button.FlatAppearance.BorderSize = 0;

            button.Click += (_, _) =>
            {
                using var stageThree = new StageThreeForm();
                stageThree.ShowDialog(sidebar.FindForm());
            };

            sidebar.Controls.Add(button);
            button.BringToFront();

            void Reposition(object? sender, EventArgs e)
            {
                if (button.IsDisposed || logoutControl.IsDisposed) return;

                button.Width = Math.Max(120, sidebar.ClientSize.Width - 12);
                button.Left = 6;

                // Keep TCP Chat clearly above Logout.
                button.Top = Math.Max(8, logoutControl.Top - button.Height - 55);

                button.BringToFront();
            }

            sidebar.Resize += Reposition;
            logoutControl.LocationChanged += Reposition;

            Reposition(null, EventArgs.Empty);
        }
    }
}
