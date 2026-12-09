
using System.Collections.Concurrent;
using System.Data;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Student_Grades_Management_System.Data;

namespace Student_Grades_Management_System
{
    public sealed class StageThreeForm : Form
    {
        private static readonly Color Page = Color.FromArgb(248, 246, 240);
        private static readonly Color Card = Color.White;
        private static readonly Color Ink = Color.FromArgb(48, 59, 54);
        private static readonly Color Muted = Color.FromArgb(112, 120, 113);
        private static readonly Color Sage = Color.FromArgb(111, 139, 119);
        private static readonly Color Rose = Color.FromArgb(190, 139, 145);

        // Gives the user enough time to see progress and cancel.
        // This does not replace or modify database records.
        private const int AnalysisStepDelayMs = 25;

        private readonly Button btnAnalyze =
            MakeButton("Run Grade Analysis", Sage, Color.White);

        private readonly Button btnCancel =
            MakeButton("Cancel", Color.FromArgb(239, 225, 222), Ink);

        private readonly ProgressBar progress = new()
        {
            Minimum = 0,
            Maximum = 100,
            Dock = DockStyle.Fill,
            Style = ProgressBarStyle.Continuous
        };

        private readonly Label lblProgress = MakeLabel("Ready", 9, true);
        private readonly Label lblAnalysisResult =
            MakeLabel("No analysis has been run yet.", 10);

        private readonly Label lblServerStatus =
            MakeLabel("● Stopped", 10, true);

        private readonly Label lblConnections =
            MakeLabel("Connected clients: 0", 9, true);

        private readonly TextBox txtPort = new()
        {
            Text = "5055",
            Width = 78,
            MaxLength = 5
        };

        private readonly TextBox txtServerIp = new()
        {
            Text = "127.0.0.1",
            Width = 145
        };

        private readonly Button btnStartServer =
            MakeButton("Start TCP Server", Sage, Color.White);

        private readonly Button btnStopServer =
            MakeButton("Stop Server", Color.FromArgb(239, 225, 222), Ink);

        private readonly Button btnConnectClient =
            MakeButton("Connect Client", Rose, Color.White);

        private readonly Button btnDisconnectClient =
            MakeButton("Disconnect Clients", Color.FromArgb(239, 225, 222), Ink);

        private readonly Button btnSend =
            MakeButton("Send Message", Sage, Color.White);

        private readonly TextBox txtMessage = new()
        {
            Width = 330,
            PlaceholderText = "Write a message and press Send..."
        };

        private readonly RichTextBox txtChat = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Color.FromArgb(252, 251, 248),
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9.5F),
            DetectUrls = false
        };

        private readonly Label lblClientCount =
            MakeLabel("Local client connections: 0", 9);

        // Lab 11 demonstrations (built directly in code; no Designer file).
        private readonly Button btnFreezeDemo =
            MakeButton("Freeze UI Demo", Rose, Color.White);
        private readonly Button btnThreadDemo =
            MakeButton("Start Thread Demo", Sage, Color.White);
        private readonly Button btnStartTaskDemo =
            MakeButton("Start Task.Run Work", Sage, Color.White);
        private readonly Button btnCancelTaskDemo =
            MakeButton("Cancel Work", Color.FromArgb(239, 225, 222), Ink);
        private readonly Button btnRaceDemo =
            MakeButton("Race Condition", Rose, Color.White);
        private readonly Button btnSafeCounterDemo =
            MakeButton("Safe Counter (lock)", Sage, Color.White);
        private readonly Button btnResetLab11 =
            MakeButton("Reset", Color.FromArgb(239, 225, 222), Ink);

        private readonly ProgressBar lab11Progress = new()
        {
            Minimum = 0,
            Maximum = 100,
            Dock = DockStyle.Fill,
            Style = ProgressBarStyle.Continuous
        };

        private readonly Label lblLab11Status =
            MakeLabel("Ready for Lab 11 demonstrations.", 9, true);
        private readonly Label lblThreadStatus =
            MakeLabel("Thread: not started", 9);
        private readonly Label lblCounterResult =
            MakeLabel("Counter results will appear here.", 9);
        private readonly ListBox lstLab11Log = new()
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(252, 251, 248),
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9F),
            IntegralHeight = false,
            HorizontalScrollbar = true
        };

        private readonly object safeCounterLock = new();
        private CancellationTokenSource? lab11Cts;
        private Task? lab11Task;
        private bool lab11CounterRunning;

        private readonly CancellationTokenSource lifetimeCts = new();

        private CancellationTokenSource? analysisCts;
        private CancellationTokenSource? serverCts;
        private TcpListener? listener;
        private Task? acceptTask;

        private readonly ConcurrentDictionary<int, ServerPeer> serverPeers = new();
        private readonly ConcurrentDictionary<int, OutboundPeer> outboundPeers = new();
        private readonly ConcurrentDictionary<int, Task> serverPeerTasks = new();
        private readonly ConcurrentDictionary<int, Task> outboundReadTasks = new();

        private Task? analysisTask;
        private bool allowCloseAfterShutdown;

        private int nextServerPeerId;
        private int nextOutboundPeerId;
        private bool closing;

        private sealed class AnalysisProgress
        {
            public int Percent { get; init; }
            public int Processed { get; init; }
            public int Total { get; init; }
        }

        private sealed class ServerPeer : IDisposable
        {
            public TcpClient Client { get; }
            public StreamReader Reader { get; }
            public StreamWriter Writer { get; }
            public SemaphoreSlim WriteGate { get; } = new(1, 1);
            private int disposed;

            public ServerPeer(TcpClient client)
            {
                Client = client;
                NetworkStream stream = client.GetStream();

                Reader = new StreamReader(
                    stream, new UTF8Encoding(false), false, 1024, true);

                Writer = new StreamWriter(
                    stream, new UTF8Encoding(false), 1024, true)
                {
                    AutoFlush = true,
                    NewLine = "\n"
                };
            }

            public async Task SendAsync(string message, CancellationToken token)
            {
                await WriteGate.WaitAsync(token);
                try
                {
                    await Writer.WriteLineAsync(message.AsMemory(), token);
                }
                finally
                {
                    WriteGate.Release();
                }
            }

            public void Dispose()
            {
                // Closing the socket unblocks pending async reads/writes.
                // Do not dispose WriteGate here: an in-flight SendAsync may
                // still need to Release() it in its finally block.
                if (Interlocked.Exchange(ref disposed, 1) != 0)
                    return;

                try { Client.Close(); } catch { }
            }
        }

        private sealed class OutboundPeer : IDisposable
        {
            public int Id { get; }
            public TcpClient Client { get; }
            public StreamReader Reader { get; }
            public StreamWriter Writer { get; }
            public SemaphoreSlim WriteGate { get; } = new(1, 1);
            private int disposed;

            public OutboundPeer(int id, TcpClient client)
            {
                Id = id;
                Client = client;
                NetworkStream stream = client.GetStream();

                Reader = new StreamReader(
                    stream, new UTF8Encoding(false), false, 1024, true);

                Writer = new StreamWriter(
                    stream, new UTF8Encoding(false), 1024, true)
                {
                    AutoFlush = true,
                    NewLine = "\n"
                };
            }

            public async Task SendAsync(string message, CancellationToken token)
            {
                await WriteGate.WaitAsync(token);
                try
                {
                    await Writer.WriteLineAsync(message.AsMemory(), token);
                }
                finally
                {
                    WriteGate.Release();
                }
            }

            public void Dispose()
            {
                // Closing the socket unblocks ReadLineAsync/WriteLineAsync.
                // Keep the semaphore alive until any pending SendAsync has
                // left its finally block and released the gate.
                if (Interlocked.Exchange(ref disposed, 1) != 0)
                    return;

                try { Client.Close(); } catch { }
            }
        }

        public StageThreeForm()
        {
            Text = "Stage 3 | Grade Processing & TCP Notifications";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(920, 680);
            Size = new Size(1180, 820);
            BackColor = Page;
            Font = new Font("Segoe UI", 9F);

            BuildInterface();
            WireEvents();
            UpdateServerControls(false);
            UpdateClientControls();
            btnCancelTaskDemo.Enabled = false;

            AppendChat(
                "System",
                "Ready. Start the server, then connect one or more clients.",
                Color.Gray);
        }

        private void BuildInterface()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                // Slightly reduce only the top padding to lift the Stage 3 header.
                Padding = new Padding(22, 12, 22, 22),
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Page
            };

            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 82,
                BackColor = Page
            };

            var title = new Label
            {
                Text = "Stage 3",
                AutoSize = true,
                Font = new Font("Segoe UI", 21, FontStyle.Bold),
                ForeColor = Ink,
                Location = new Point(0, -14)
            };

            var subtitle = new Label
            {
                Text = "Background grade analysis  ·  TCP grade-result notifications",
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Muted,
                Location = new Point(2, 48)
            };

            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            root.Controls.Add(header, 0, 0);

            var tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.5F)
            };

            tabs.TabPages.Add(BuildProcessingTab());
            tabs.TabPages.Add(BuildNetworkTab());
            tabs.TabPages.Add(BuildLab11Tab());

            root.Controls.Add(tabs, 0, 1);
        }

        private TabPage BuildProcessingTab()
        {
            var tab = new TabPage("  Async Processing  ")
            {
                BackColor = Page,
                Padding = new Padding(18)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(4)
            };

            for (int i = 0; i < 5; i++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            tab.Controls.Add(layout);

            layout.Controls.Add(SectionTitle("Grade analysis"), 0, 0);

            layout.Controls.Add(new Label
            {
                Text = "Reads actual grade records asynchronously. When the server is running, the completed record count and average are sent to connected staff clients as a grade-analysis update.",
                AutoSize = true,
                ForeColor = Muted,
                MaximumSize = new Size(900, 0),
                Margin = new Padding(0, 6, 0, 16)
            }, 0, 1);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                Margin = new Padding(0, 2, 0, 12)
            };

            actions.Controls.Add(btnAnalyze);
            actions.Controls.Add(btnCancel);
            layout.Controls.Add(actions, 0, 2);

            var progressPanel = CardPanel();
            progressPanel.AutoSize = false;
            progressPanel.Size = new Size(850, 86);
            progressPanel.Padding = new Padding(18);

            var progressLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2
            };

            progressLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            progressLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

            progressPanel.Controls.Add(progressLayout);
            progressLayout.Controls.Add(lblProgress, 0, 0);
            progressLayout.Controls.Add(progress, 0, 1);

            layout.Controls.Add(progressPanel, 0, 3);

            lblAnalysisResult.Dock = DockStyle.Top;
            lblAnalysisResult.Padding = new Padding(0, 16, 0, 0);

            layout.Controls.Add(lblAnalysisResult, 0, 4);

            return tab;
        }

        private TabPage BuildNetworkTab()
        {
            var tab = new TabPage("  TCP Grade Notifications  ")
            {
                BackColor = Page,
                Padding = new Padding(14)
            };

            // Fixed-height control cards prevent labels and buttons from
            // colliding when Windows uses a different DPI or font scale.
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            tab.Controls.Add(layout);

            // ---------------- SERVER CONTROLS ----------------
            var serverCard = CardPanel();
            serverCard.Dock = DockStyle.Fill;
            serverCard.AutoSize = false;
            serverCard.Margin = new Padding(0, 0, 0, 10);
            serverCard.Padding = new Padding(12);

            var serverGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            serverGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14));
            serverGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
            serverGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            serverGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            serverGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
            serverGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 48));

            txtPort.Dock = DockStyle.Fill;
            txtPort.Margin = new Padding(5, 4, 10, 4);
            txtPort.TextAlign = HorizontalAlignment.Center;

            ConfigureNetworkButton(btnStartServer);
            ConfigureNetworkButton(btnStopServer);

            lblServerStatus.Dock = DockStyle.Fill;
            lblServerStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblServerStatus.AutoSize = false;
            lblServerStatus.Margin = new Padding(5, 2, 5, 2);

            lblConnections.Dock = DockStyle.Fill;
            lblConnections.TextAlign = ContentAlignment.MiddleLeft;
            lblConnections.AutoSize = false;
            lblConnections.Margin = new Padding(5, 2, 5, 2);

            var portLabel = FieldLabel("Port");
            portLabel.Dock = DockStyle.Fill;
            portLabel.TextAlign = ContentAlignment.MiddleLeft;
            portLabel.Margin = new Padding(3);

            serverGrid.Controls.Add(portLabel, 0, 0);
            serverGrid.Controls.Add(txtPort, 1, 0);
            serverGrid.Controls.Add(btnStartServer, 2, 0);
            serverGrid.Controls.Add(btnStopServer, 3, 0);
            serverGrid.Controls.Add(lblServerStatus, 0, 1);
            serverGrid.SetColumnSpan(lblServerStatus, 2);
            serverGrid.Controls.Add(lblConnections, 2, 1);
            serverGrid.SetColumnSpan(lblConnections, 2);

            serverCard.Controls.Add(serverGrid);
            layout.Controls.Add(serverCard, 0, 0);

            // ---------------- CLIENT CONTROLS ----------------
            var clientCard = CardPanel();
            clientCard.Dock = DockStyle.Fill;
            clientCard.AutoSize = false;
            clientCard.Margin = new Padding(0, 0, 0, 10);
            clientCard.Padding = new Padding(12);

            var clientGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            clientGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
            clientGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
            clientGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
            clientGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
            clientGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            clientGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            var serverIpLabel = FieldLabel("Server IP");
            serverIpLabel.Dock = DockStyle.Fill;
            serverIpLabel.TextAlign = ContentAlignment.MiddleLeft;
            serverIpLabel.Margin = new Padding(3);

            txtServerIp.Dock = DockStyle.Fill;
            txtServerIp.Margin = new Padding(5, 4, 10, 4);

            var clientPortNote = new Label
            {
                Text = "Port: same as server port above",
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(5, 0, 0, 0),
                Margin = new Padding(3),
                Font = new Font("Segoe UI", 8.5F)
            };

            ConfigureNetworkButton(btnConnectClient);
            ConfigureNetworkButton(btnDisconnectClient);

            lblClientCount.Dock = DockStyle.Fill;
            lblClientCount.AutoSize = false;
            lblClientCount.TextAlign = ContentAlignment.MiddleLeft;
            lblClientCount.Margin = new Padding(5, 2, 3, 2);

            clientGrid.Controls.Add(serverIpLabel, 0, 0);
            clientGrid.Controls.Add(txtServerIp, 1, 0);
            clientGrid.Controls.Add(clientPortNote, 2, 0);
            clientGrid.SetColumnSpan(clientPortNote, 2);

            clientGrid.Controls.Add(btnConnectClient, 0, 1);
            clientGrid.Controls.Add(btnDisconnectClient, 1, 1);
            clientGrid.SetColumnSpan(btnDisconnectClient, 2);
            clientGrid.Controls.Add(lblClientCount, 3, 1);

            clientCard.Controls.Add(clientGrid);
            layout.Controls.Add(clientCard, 0, 1);

            // ---------------- CHAT AREA ----------------
            var chatCard = CardPanel();
            chatCard.Dock = DockStyle.Fill;
            chatCard.AutoSize = false;
            chatCard.Margin = new Padding(0);
            chatCard.Padding = new Padding(12);

            var chatLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            chatLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            chatLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            chatLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            chatCard.Controls.Add(chatLayout);

            txtChat.Dock = DockStyle.Fill;
            txtChat.Margin = new Padding(0);
            chatLayout.Controls.Add(txtChat, 0, 0);

            var sendGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 8, 0, 0),
                Padding = new Padding(0)
            };
            sendGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            sendGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            sendGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            txtMessage.Dock = DockStyle.Fill;
            txtMessage.Margin = new Padding(0, 2, 10, 2);

            ConfigureNetworkButton(btnSend);
            btnSend.Margin = new Padding(0, 2, 0, 2);

            sendGrid.Controls.Add(txtMessage, 0, 0);
            sendGrid.Controls.Add(btnSend, 1, 0);
            chatLayout.Controls.Add(sendGrid, 0, 1);

            layout.Controls.Add(chatCard, 0, 2);
            return tab;
        }

        private TabPage BuildLab11Tab()
        {
            var tab = new TabPage("  Lab 11 Demos  ")
            {
                BackColor = Page,
                Padding = new Padding(16)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(4)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            tab.Controls.Add(layout);

            layout.Controls.Add(SectionTitle("Lab 11 – Responsive Processing & Synchronization"), 0, 0);

            layout.Controls.Add(new Label
            {
                Text = "These small demonstrations cover Thread, UI freezing, Task.Run, progress, cancellation, race conditions, and lock synchronization.",
                AutoSize = true,
                ForeColor = Muted,
                MaximumSize = new Size(900, 0),
                Margin = new Padding(0, 4, 0, 12)
            }, 0, 1);

            var threadPanel = CardPanel();
            threadPanel.Dock = DockStyle.Top;
            threadPanel.Padding = new Padding(12);
            threadPanel.AutoSize = true;
            var threadLayout = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true
            };
            threadLayout.Controls.Add(btnFreezeDemo);
            threadLayout.Controls.Add(btnThreadDemo);
            threadLayout.Controls.Add(lblThreadStatus);
            threadPanel.Controls.Add(threadLayout);
            layout.Controls.Add(threadPanel, 0, 2);

            var taskPanel = CardPanel();
            taskPanel.Dock = DockStyle.Top;
            taskPanel.Padding = new Padding(12);
            taskPanel.AutoSize = true;
            var taskLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 3
            };
            taskLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            taskLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            taskLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var taskButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true
            };
            taskButtons.Controls.Add(btnStartTaskDemo);
            taskButtons.Controls.Add(btnCancelTaskDemo);
            taskLayout.Controls.Add(taskButtons, 0, 0);
            taskLayout.Controls.Add(lab11Progress, 0, 1);
            taskLayout.Controls.Add(lblLab11Status, 0, 2);
            taskPanel.Controls.Add(taskLayout);
            layout.Controls.Add(taskPanel, 0, 3);

            var bottomPanel = CardPanel();
            bottomPanel.Dock = DockStyle.Fill;
            bottomPanel.Padding = new Padding(12);
            bottomPanel.AutoSize = false;

            var bottomLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3
            };
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var counterButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true
            };
            counterButtons.Controls.Add(btnRaceDemo);
            counterButtons.Controls.Add(btnSafeCounterDemo);
            counterButtons.Controls.Add(btnResetLab11);
            bottomLayout.Controls.Add(counterButtons, 0, 0);
            bottomLayout.Controls.Add(lblCounterResult, 0, 1);
            bottomLayout.Controls.Add(lstLab11Log, 0, 2);
            bottomPanel.Controls.Add(bottomLayout);
            layout.Controls.Add(bottomPanel, 0, 4);

            return tab;
        }

        private static void ConfigureNetworkButton(Button button)
        {
            button.AutoSize = false;
            button.Dock = DockStyle.Fill;
            button.MinimumSize = new Size(0, 34);
            button.Margin = new Padding(5, 4, 5, 4);
            button.Padding = new Padding(4, 0, 4, 0);
        }

        private void WireEvents()
        {
            btnAnalyze.Click += (_, _) =>
            {
                if (analysisTask == null || analysisTask.IsCompleted)
                    analysisTask = RunGradeAnalysisAsync();
            };
            btnCancel.Click += (_, _) => CancelGradeAnalysis();

            btnStartServer.Click += async (_, _) => await StartServerAsync();
            btnStopServer.Click += async (_, _) => await StopServerAsync();

            btnConnectClient.Click += async (_, _) => await ConnectClientAsync();
            btnDisconnectClient.Click += async (_, _) => await DisconnectClientsAsync();

            btnSend.Click += async (_, _) => await SendMessageAsync();

            txtMessage.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await SendMessageAsync();
                }
            };

            btnFreezeDemo.Click += (_, _) => RunFreezeDemo();
            btnThreadDemo.Click += (_, _) => RunThreadDemo();
            btnStartTaskDemo.Click += async (_, _) => await RunLab11TaskDemoAsync();
            btnCancelTaskDemo.Click += (_, _) => CancelLab11TaskDemo();
            btnRaceDemo.Click += async (_, _) => await RunCounterDemoAsync(useLock: false);
            btnSafeCounterDemo.Click += async (_, _) => await RunCounterDemoAsync(useLock: true);
            btnResetLab11.Click += (_, _) => ResetLab11Demo();

            FormClosing += StageThreeForm_FormClosing;
        }

        // ================= LAB 11 DEMONSTRATIONS =================

        private void LogLab11(string message)
        {
            SafeUi(() =>
            {
                lstLab11Log.Items.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
                lstLab11Log.TopIndex = lstLab11Log.Items.Count - 1;
            });
        }

        private void ResetLab11Demo()
        {
            // Do not reset the display while a cancellable task is still running.
            if (lab11Cts != null || lab11CounterRunning)
            {
                MessageBox.Show(
                    this,
                    "Wait for the current Lab 11 operation to finish before resetting.",
                    "Lab 11",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            lab11Progress.Value = 0;
            lblLab11Status.Text = "Ready for Lab 11 demonstrations.";
            lblThreadStatus.Text = "Thread: not started";
            lblCounterResult.Text = "Counter results will appear here.";
            lstLab11Log.Items.Clear();

            LogLab11("Lab 11 demonstrations were reset.");
        }

        private void RunFreezeDemo()
        {
            // Intentional UI-thread blocking for teaching purposes only.
            lblLab11Status.Text = "Freeze demo: the UI is blocked for 2 seconds...";
            LogLab11("Freeze demo started. The UI thread is deliberately blocked.");
            Thread.Sleep(2000);
            lblLab11Status.Text = "Freeze demo finished. The UI was unresponsive during the delay.";
            LogLab11("Freeze demo finished. Use Task.Run for CPU-bound work to keep the UI responsive.");
        }

        private void RunThreadDemo()
        {
            lblThreadStatus.Text = "Thread: running...";
            LogLab11("Starting a dedicated background Thread.");

            var worker = new Thread(() =>
            {
                Thread.Sleep(700);
                SafeUi(() =>
                {
                    lblThreadStatus.Text = "Thread: completed (UI updated safely).";
                    LogLab11("Background Thread completed and updated the form safely.");
                });
            })
            {
                IsBackground = true,
                Name = "Lab11ExampleThread"
            };

            worker.Start();
        }

        private async Task RunLab11TaskDemoAsync()
        {
            if (lab11Cts != null || closing)
                return;

            var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeCts.Token);
            lab11Cts = cts;
            CancellationToken token = cts.Token;

            btnStartTaskDemo.Enabled = false;
            btnCancelTaskDemo.Enabled = true;
            lab11Progress.Value = 0;
            lblLab11Status.Text = "Task.Run work is running...";
            LogLab11("Task.Run demo started. The UI should remain responsive.");

            IProgress<int> reporter = new Progress<int>(value =>
            {
                if (closing || IsDisposed || cts.IsCancellationRequested)
                    return;

                lab11Progress.Value = Math.Clamp(value, 0, 100);
                lblLab11Status.Text = $"Task.Run progress: {value}%";
            });

            try
            {
                lab11Task = Task.Run(() =>
                {
                    for (int i = 1; i <= 100; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        Thread.Sleep(35); // Simulates CPU-bound work for the lab demo.
                        reporter.Report(i);
                    }
                }, token);

                await lab11Task;
                token.ThrowIfCancellationRequested();
                lab11Progress.Value = 100;
                lblLab11Status.Text = "Task.Run work completed.";
                LogLab11("Task.Run demo completed successfully.");
            }
            catch (OperationCanceledException)
            {
                lblLab11Status.Text = "Task.Run work cancelled.";
                LogLab11("Task.Run demo was cancelled by the user.");
            }
            catch (Exception ex)
            {
                lblLab11Status.Text = "Task.Run work failed.";
                LogLab11("Task.Run error: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Lab 11 Task Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (ReferenceEquals(lab11Cts, cts))
                    lab11Cts = null;

                lab11Task = null;
                cts.Dispose();

                if (!closing && !IsDisposed)
                {
                    btnStartTaskDemo.Enabled = true;
                    btnCancelTaskDemo.Enabled = false;
                }
            }
        }

        private void CancelLab11TaskDemo()
        {
            if (lab11Cts == null)
                return;

            btnCancelTaskDemo.Enabled = false;
            lblLab11Status.Text = "Cancelling Task.Run work...";
            lab11Cts.Cancel();
        }

        private async Task RunCounterDemoAsync(bool useLock)
        {
            const int workerCount = 4;
            const int incrementsPerWorker = 50000;
            int counter = 0;

            btnRaceDemo.Enabled = false;
            btnSafeCounterDemo.Enabled = false;
            lab11CounterRunning = true;
            lblCounterResult.Text = useLock
                ? "Running synchronized counter..."
                : "Running unsynchronized counter...";

            try
            {
                await Task.Run(() =>
                {
                    Parallel.For(0, workerCount, _ =>
                    {
                        for (int i = 0; i < incrementsPerWorker; i++)
                        {
                            if (useLock)
                            {
                                lock (safeCounterLock)
                                {
                                    counter++;
                                }
                            }
                            else
                            {
                                // Deliberately unsafe: multiple workers update
                                // the same variable without synchronization.
                                int current = counter;
                                Thread.Yield();
                                counter = current + 1;
                            }
                        }
                    });
                });

                int expected = workerCount * incrementsPerWorker;
                lblCounterResult.Text =
                    $"{(useLock ? "Safe counter (lock)" : "Race condition")} – Expected: {expected:N0}, Actual: {counter:N0}";

                LogLab11(lblCounterResult.Text);
            }
            catch (Exception ex)
            {
                LogLab11("Counter demo error: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Counter Demo Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                lab11CounterRunning = false;

                if (!closing && !IsDisposed)
                {
                    btnRaceDemo.Enabled = true;
                    btnSafeCounterDemo.Enabled = true;
                }
            }
        }

        // ================= ASYNC GRADE ANALYSIS =================

        private void CancelGradeAnalysis()
        {
            if (analysisCts == null)
                return;

            btnCancel.Enabled = false;
            lblProgress.Text = "Cancelling... Please wait.";

            analysisCts.Cancel();
        }

        private async Task RunGradeAnalysisAsync()
        {
            if (analysisCts != null || closing)
                return;

            var cts = CancellationTokenSource.CreateLinkedTokenSource(
                lifetimeCts.Token);

            analysisCts = cts;
            CancellationToken token = cts.Token;

            btnAnalyze.Enabled = false;
            btnCancel.Enabled = true;

            progress.Value = 0;
            lblProgress.Text = "Connecting to database...";
            lblAnalysisResult.Text = "Analysis in progress...";

            IProgress<AnalysisProgress> reporter = new Progress<AnalysisProgress>(p =>
            {
                if (closing || IsDisposed || cts.IsCancellationRequested)
                    return;

                progress.Value = Math.Clamp(p.Percent, 0, 100);

                lblProgress.Text =
                    $"Processing records: {p.Processed:N0} / {p.Total:N0} ({p.Percent}%)";
            });

            try
            {
                var result = await AnalyzeGradesAsync(reporter, token);

                token.ThrowIfCancellationRequested();

                progress.Value = 100;
                lblProgress.Text = "Completed successfully";

                lblAnalysisResult.Text =
                    $"Records processed: {result.Count:N0}     Average score: {result.Average:0.00}";

                AppendChat(
                    "Analysis",
                    $"Completed: {result.Count} grade records; average score {result.Average:0.00}.",
                    Sage);

                // Connect the networking feature to the actual student-grades
                // workflow: publish the completed analysis summary to staff
                // clients connected to this application's TCP server.
                await PublishGradeAnalysisAsync(result.Count, result.Average);
            }
            catch (OperationCanceledException)
            {
                lblProgress.Text = "Cancelled";

                lblAnalysisResult.Text =
                    "Analysis cancelled. No database records were changed.";

                AppendChat(
                    "Analysis",
                    "Grade analysis cancelled by user.",
                    Rose);
            }
            catch (Exception ex)
            {
                lblProgress.Text = "Failed";
                lblAnalysisResult.Text = "Analysis failed. See error details.";

                AppendChat("Error", ex.Message, Color.Firebrick);

                MessageBox.Show(
                    this,
                    ex.Message,
                    "Grade Analysis Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                if (ReferenceEquals(analysisCts, cts))
                    analysisCts = null;

                cts.Dispose();

                if (!closing && !IsDisposed)
                {
                    btnAnalyze.Enabled = true;
                    btnCancel.Enabled = false;
                }
            }
        }

        private static async Task<(int Count, decimal Average)> AnalyzeGradesAsync(
            IProgress<AnalysisProgress> reporter,
            CancellationToken token)
        {
            await using var connection = DatabaseConnection.GetConnection();

            await connection.OpenAsync(token).ConfigureAwait(false);

            int total;

            await using (var countCommand = new SqlCommand(
                "SELECT COUNT(*) FROM dbo.Grades;",
                connection))
            {
                total = Convert.ToInt32(
                    await countCommand.ExecuteScalarAsync(token).ConfigureAwait(false) ?? 0);
            }

            var scores = new List<decimal>(Math.Max(0, total));

            await using (var command = new SqlCommand(
                "SELECT Score FROM dbo.Grades ORDER BY GradeID;",
                connection))
            await using (var reader = await command.ExecuteReaderAsync(
                CommandBehavior.SequentialAccess,
                token).ConfigureAwait(false))
            {
                int processed = 0;

                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();

                    if (!reader.IsDBNull(0))
                        scores.Add(Convert.ToDecimal(reader.GetValue(0)));

                    processed++;

                    int percent = total == 0
                        ? 100
                        : (int)(processed * 100.0 / total);

                    reporter.Report(new AnalysisProgress
                    {
                        Percent = percent,
                        Processed = processed,
                        Total = total
                    });

                    // Allows the UI to process Cancel while the analysis
                    // is running, even when SQL returns records very fast.
                    await Task.Delay(AnalysisStepDelayMs, token).ConfigureAwait(false);
                }
            }

            token.ThrowIfCancellationRequested();

            decimal average = scores.Count == 0
                ? 0
                : scores.Average();

            reporter.Report(new AnalysisProgress
            {
                Percent = 100,
                Processed = total,
                Total = total
            });

            return (total, average);
        }

        // ================= TCP SERVER =================

        private async Task StartServerAsync()
        {
            if (listener != null)
                return;

            if (!TryGetPort(out int port))
            {
                MessageBox.Show(
                    this,
                    "Enter a valid TCP port between 1 and 65535.",
                    "Invalid Port",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            try
            {
                serverCts = CancellationTokenSource.CreateLinkedTokenSource(
                    lifetimeCts.Token);

                listener = new TcpListener(IPAddress.Any, port);
                listener.Start();

                UpdateServerControls(true);

                AppendChat(
                    "System",
                    $"TCP server is listening on port {port} (all network interfaces).",
                    Sage);

                acceptTask = AcceptClientsAsync(listener, serverCts.Token);

                await Task.Yield();
            }
            catch (Exception ex)
            {
                listener?.Stop();
                listener = null;

                serverCts?.Dispose();
                serverCts = null;

                UpdateServerControls(false);

                AppendChat("Error", ex.Message, Color.Firebrick);

                MessageBox.Show(
                    this,
                    ex.Message,
                    "TCP Server Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task AcceptClientsAsync(
            TcpListener activeListener,
            CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    TcpClient client =
                        await activeListener.AcceptTcpClientAsync(token);

                    client.NoDelay = true;

                    int id = Interlocked.Increment(ref nextServerPeerId);
                    var peer = new ServerPeer(client);

                    if (!serverPeers.TryAdd(id, peer))
                    {
                        peer.Dispose();
                        continue;
                    }

                    UpdateConnectionCount();

                    AppendChat(
                        "System",
                        $"Client #{id} connected from {client.Client.RemoteEndPoint}.",
                        Sage);

                    Task peerTask = HandleServerPeerAsync(id, peer, token);
                    serverPeerTasks[id] = peerTask;
                    _ = RemoveServerPeerTaskWhenCompleteAsync(id, peerTask);
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!closing)
                    AppendChat("Error", "Server accept error: " + ex.Message, Color.Firebrick);
            }
        }

        private async Task HandleServerPeerAsync(
            int id,
            ServerPeer peer,
            CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    string? message = await peer.Reader.ReadLineAsync(token);

                    if (message == null)
                        break;

                    AppendChat($"Client #{id}", message,
                        Color.FromArgb(91, 119, 151));

                    // Lab 13's final chat flow: one connected client sends
                    // a line and the server broadcasts it to every client.
                    string broadcastMessage = $"Client #{id}: {message}";
                    await BroadcastToClientsAsync(broadcastMessage, token);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException ex)
            {
                if (!closing && !token.IsCancellationRequested)
                    AppendChat("Network", $"Client #{id} connection lost: {ex.Message}", Rose);
            }
            catch (Exception ex)
            {
                if (!closing && !token.IsCancellationRequested)
                    AppendChat("Error", $"Client #{id}: {ex.Message}", Color.Firebrick);
            }
            finally
            {
                serverPeers.TryRemove(id, out _);
                peer.Dispose();

                UpdateConnectionCount();

                if (!closing)
                    AppendChat("System", $"Client #{id} disconnected.", Muted);
            }
        }


        private async Task PublishGradeAnalysisAsync(int recordCount, decimal average)
        {
            // A grade update is sent only when this application's TCP server
            // is active and at least one remote client is connected.
            CancellationTokenSource? currentServerCts = serverCts;
            if (currentServerCts == null || serverPeers.IsEmpty)
                return;

            string update =
                $"GRADE_ANALYSIS_UPDATE | Records: {recordCount} | Average: {average:0.00}";

            try
            {
                await BroadcastToClientsAsync(update, currentServerCts.Token);
                AppendChat(
                    "Grade Update",
                    "The completed grade-analysis summary was sent to connected TCP clients.",
                    Sage);
            }
            catch (OperationCanceledException) when (currentServerCts.IsCancellationRequested)
            {
                AppendChat(
                    "Grade Update",
                    "The analysis finished, but the TCP server stopped before the update could be sent.",
                    Rose);
            }
            catch (Exception ex)
            {
                // A notification failure must not turn a successful,
                // read-only database analysis into a failed analysis.
                AppendChat(
                    "Network",
                    $"Could not publish the grade-analysis update: {ex.Message}",
                    Rose);
            }
        }

        private async Task BroadcastToClientsAsync(
            string message,
            CancellationToken token)
        {
            // Take a stable snapshot so peers can connect/disconnect while
            // this broadcast is being delivered.
            var peers = serverPeers.ToArray();
            int delivered = 0;

            foreach (var pair in peers)
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    await pair.Value.SendAsync(message, token);
                    delivered++;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    if (!closing && !token.IsCancellationRequested)
                    {
                        AppendChat(
                            "Network",
                            $"Broadcast to client #{pair.Key} failed: {ex.Message}",
                            Rose);
                    }
                }
            }

            AppendChat(
                "Server",
                $"Broadcast delivered to {delivered} of {peers.Length} connected client(s).",
                Sage);
        }

        private async Task RemoveServerPeerTaskWhenCompleteAsync(int id, Task task)
        {
            try { await task; }
            catch { /* The peer handler logs and handles its own errors. */ }

            if (serverPeerTasks.TryGetValue(id, out Task? tracked)
                && ReferenceEquals(tracked, task))
            {
                serverPeerTasks.TryRemove(id, out _);
            }
        }

        private async Task RemoveOutboundReadTaskWhenCompleteAsync(int id, Task task)
        {
            try { await task; }
            catch { /* The receive loop logs and handles its own errors. */ }

            if (outboundReadTasks.TryGetValue(id, out Task? tracked)
                && ReferenceEquals(tracked, task))
            {
                outboundReadTasks.TryRemove(id, out _);
            }
        }

        // ================= TCP CLIENT =================

        private async Task ConnectClientAsync()
        {
            if (!TryGetPort(out int port))
            {
                MessageBox.Show("Enter a valid TCP port.");
                return;
            }

            string host = txtServerIp.Text.Trim();

            if (string.IsNullOrWhiteSpace(host))
            {
                MessageBox.Show("Enter the server IP address.");
                return;
            }

            var client = new TcpClient();

            try
            {
                client.NoDelay = true;

                await client.ConnectAsync(host, port, lifetimeCts.Token);

                int id = Interlocked.Increment(ref nextOutboundPeerId);
                var peer = new OutboundPeer(id, client);

                outboundPeers[id] = peer;

                UpdateClientControls();

                AppendChat(
                    "System",
                    $"Local client #{id} connected to {host}:{port}.",
                    Sage);

                Task readTask = ReadFromServerAsync(peer, lifetimeCts.Token);
                outboundReadTasks[id] = readTask;
                _ = RemoveOutboundReadTaskWhenCompleteAsync(id, readTask);
            }
            catch (Exception ex)
            {
                client.Dispose();

                AppendChat(
                    "Error",
                    $"Client connection failed: {ex.Message}",
                    Color.Firebrick);

                MessageBox.Show(
                    this,
                    ex.Message,
                    "TCP Client Connection Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task ReadFromServerAsync(
            OutboundPeer peer,
            CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    string? response = await peer.Reader.ReadLineAsync(token);

                    if (response == null)
                        break;

                    AppendChat(
                        $"Server → Client #{peer.Id}",
                        response,
                        Sage);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!closing && !token.IsCancellationRequested)
                    AppendChat("Network", $"Client #{peer.Id}: {ex.Message}", Rose);
            }
            finally
            {
                outboundPeers.TryRemove(peer.Id, out _);
                peer.Dispose();

                UpdateClientControls();

                if (!closing)
                    AppendChat("System", $"Local client #{peer.Id} disconnected.", Muted);
            }
        }

        private async Task SendMessageAsync()
        {
            string message = txtMessage.Text.Trim();

            if (message.Length == 0)
                return;

            if (message.Contains('\n') || message.Contains('\r'))
            {
                MessageBox.Show("Please send one line per message.");
                return;
            }

            if (outboundPeers.IsEmpty)
            {
                MessageBox.Show(
                    "Connect at least one client before sending a message.");
                return;
            }

            // A chat message is sent by one client connection. The server
            // then broadcasts it to all connected peers, including the sender.
            var sender = outboundPeers.OrderBy(pair => pair.Key).FirstOrDefault();
            if (sender.Value == null)
                return;

            try
            {
                await sender.Value.SendAsync(message, lifetimeCts.Token);

                AppendChat(
                    $"You → Client #{sender.Key}",
                    message,
                    Rose);

                txtMessage.Clear();
            }
            catch (Exception ex)
            {
                AppendChat(
                    "Error",
                    $"Send to client #{sender.Key} failed: {ex.Message}",
                    Color.Firebrick);
            }
        }

        private async Task DisconnectClientsAsync()
        {
            foreach (var pair in outboundPeers.ToArray())
            {
                if (outboundPeers.TryRemove(pair.Key, out var peer))
                    peer.Dispose();
            }

            UpdateClientControls();

            // Closing each socket releases any pending ReadLineAsync call.
            // Await the reader tasks before the form or its resources close.
            Task[] pendingReaders = outboundReadTasks.Values.ToArray();
            if (pendingReaders.Length > 0)
            {
                try { await Task.WhenAll(pendingReaders); }
                catch { /* Individual reader errors are already logged. */ }
            }

            outboundReadTasks.Clear();

            AppendChat(
                "System",
                "All outbound client connections were closed.",
                Muted);
        }

        // ================= STOP / CLEANUP =================

        private async Task StopServerAsync()
        {
            if (listener == null && serverCts == null)
                return;

            var cts = serverCts;
            serverCts = null;

            try { cts?.Cancel(); } catch { }
            try { listener?.Stop(); } catch { }

            listener = null;

            if (acceptTask != null)
            {
                try { await acceptTask; } catch { }
                acceptTask = null;
            }

            // Stop accepting first, then close every accepted socket. This
            // includes a client accepted just before cancellation was observed.
            foreach (var pair in serverPeers.ToArray())
            {
                if (serverPeers.TryRemove(pair.Key, out var peer))
                    peer.Dispose();
            }

            // Closing the sockets above releases each peer's pending read.
            // Wait before disposing the server cancellation source.
            Task[] pendingPeerTasks = serverPeerTasks.Values.ToArray();
            if (pendingPeerTasks.Length > 0)
            {
                try { await Task.WhenAll(pendingPeerTasks); }
                catch { /* Individual peer errors are already logged. */ }
            }

            serverPeerTasks.Clear();
            cts?.Dispose();

            UpdateConnectionCount();
            UpdateServerControls(false);

            AppendChat(
                "System",
                "TCP server stopped; active server-side client connections were closed.",
                Rose);
        }

        private async void StageThreeForm_FormClosing(
            object? sender,
            FormClosingEventArgs e)
        {
            if (allowCloseAfterShutdown)
                return;

            // FormClosing is synchronous. Cancel the first close attempt,
            // finish async cleanup, then close the form a second time.
            e.Cancel = true;

            if (closing)
                return;

            await ShutdownAsync();

            allowCloseAfterShutdown = true;
            if (!IsDisposed)
                Close();
        }

        private async Task ShutdownAsync()
        {
            if (closing)
                return;

            closing = true;

            try { lifetimeCts.Cancel(); } catch { }
            try { analysisCts?.Cancel(); } catch { }
            try { lab11Cts?.Cancel(); } catch { }

            // Let the Lab 11 demonstration stop before disposing shared resources.
            Task? currentLab11Task = lab11Task;
            if (currentLab11Task != null)
            {
                try { await currentLab11Task; }
                catch { /* The demo handles cancellation and reports its own errors. */ }
            }

            // Let a running database analysis observe cancellation and finish.
            Task? currentAnalysis = analysisTask;
            if (currentAnalysis != null)
            {
                try { await currentAnalysis; }
                catch { /* RunGradeAnalysisAsync reports its own errors. */ }
            }

            await StopServerAsync();
            await DisconnectClientsAsync();

            lifetimeCts.Dispose();
        }

        // ================= UI HELPERS =================

        private bool TryGetPort(out int port)
        {
            return int.TryParse(txtPort.Text.Trim(), out port)
                && port >= 1 && port <= 65535;
        }

        private void UpdateServerControls(bool running)
        {
            if (IsDisposed)
                return;

            btnStartServer.Enabled = !running;
            btnStopServer.Enabled = running;
            txtPort.Enabled = !running;

            lblServerStatus.Text = running ? "● Running" : "● Stopped";
            lblServerStatus.ForeColor = running ? Sage : Rose;
        }

        private void UpdateConnectionCount()
        {
            SafeUi(() =>
                lblConnections.Text = $"Connected clients: {serverPeers.Count}");
        }

        private void UpdateClientControls()
        {
            SafeUi(() =>
            {
                lblClientCount.Text =
                    $"Local client connections: {outboundPeers.Count}";

                btnDisconnectClient.Enabled = !outboundPeers.IsEmpty;
                btnSend.Enabled = !outboundPeers.IsEmpty;
            });
        }

        private void AppendChat(string sender, string message, Color color)
        {
            SafeUi(() =>
            {
                txtChat.SelectionStart = txtChat.TextLength;
                txtChat.SelectionLength = 0;

                txtChat.SelectionColor = Muted;
                txtChat.AppendText($"[{DateTime.Now:HH:mm:ss}] ");

                txtChat.SelectionColor = color;
                txtChat.SelectionFont =
                    new Font(txtChat.Font, FontStyle.Bold);

                txtChat.AppendText(sender);

                txtChat.SelectionFont = txtChat.Font;
                txtChat.SelectionColor = Ink;

                txtChat.AppendText($": {message}{Environment.NewLine}");
                txtChat.SelectionColor = txtChat.ForeColor;
                txtChat.ScrollToCaret();
            });
        }

        private void SafeUi(Action action)
        {
            if (closing || IsDisposed || Disposing || !IsHandleCreated)
                return;

            if (InvokeRequired)
            {
                try { BeginInvoke(action); }
                catch (InvalidOperationException) { }
            }
            else
            {
                action();
            }
        }

        private static Panel CardPanel() =>
            new()
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Card,
                Margin = new Padding(0, 0, 0, 10),
                BorderStyle = BorderStyle.FixedSingle
            };

        private static Label SectionTitle(string text) =>
            new()
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Segoe UI", 14, FontStyle.Bold),
                ForeColor = Ink,
                Margin = new Padding(0, 0, 0, 8)
            };

        private static Label FieldLabel(string text) =>
            new()
            {
                Text = text,
                AutoSize = true,
                ForeColor = Muted,
                Padding = new Padding(4, 8, 0, 0)
            };

        private static Label MakeLabel(
            string text,
            float size,
            bool bold = false) =>
            new()
            {
                Text = text,
                AutoSize = true,
                ForeColor = Ink,
                Font = new Font(
                    "Segoe UI",
                    size,
                    bold ? FontStyle.Bold : FontStyle.Regular),
                Padding = new Padding(8, 7, 8, 0)
            };

        private static Button MakeButton(
            string text,
            Color back,
            Color fore)
        {
            var button = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(112, 34),
                BackColor = back,
                ForeColor = fore,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(5)
            };

            button.FlatAppearance.BorderSize = 0;
            return button;
        }
    }
}
