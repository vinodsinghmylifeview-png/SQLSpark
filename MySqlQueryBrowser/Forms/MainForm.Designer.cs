namespace MySqlQueryBrowser.Forms;

partial class MainForm
{
    private System.ComponentModel.IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components != null)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        mainSplit = new SplitContainer();
        rightSplit = new SplitContainer();
        statusStrip = new StatusStrip();
        lblConnection = new ToolStripStatusLabel();
        lblStatus = new ToolStripStatusLabel();
        mainSplit.Panel1.SuspendLayout();
        mainSplit.Panel2.SuspendLayout();
        mainSplit.SuspendLayout();
        rightSplit.Panel1.SuspendLayout();
        rightSplit.Panel2.SuspendLayout();
        rightSplit.SuspendLayout();
        statusStrip.SuspendLayout();
        SuspendLayout();
        //
        // mainSplit
        //
        mainSplit.Location = new Point(0, 46);
        mainSplit.Name = "mainSplit";
        mainSplit.Size = new Size(1400, 750);
        mainSplit.Panel1MinSize = 230;
        mainSplit.Panel2MinSize = 520;
        mainSplit.SplitterDistance = 300;
        mainSplit.SplitterWidth = 5;
        mainSplit.TabIndex = 0;
        mainSplit.Dock = DockStyle.Fill;
        //
        // rightSplit
        //
        rightSplit.Location = new Point(0, 0);
        rightSplit.Name = "rightSplit";
        rightSplit.Orientation = Orientation.Horizontal;
        rightSplit.Size = new Size(1095, 750);
        rightSplit.Panel1MinSize = 120;
        rightSplit.Panel2MinSize = 120;
        rightSplit.SplitterDistance = 460;
        rightSplit.SplitterWidth = 5;
        rightSplit.TabIndex = 0;
        rightSplit.Dock = DockStyle.Fill;
        //
        // statusStrip
        //
        statusStrip.Items.AddRange(new ToolStripItem[] { lblConnection, lblStatus });
        statusStrip.Location = new Point(0, 796);
        statusStrip.Name = "statusStrip";
        statusStrip.Size = new Size(1400, 24);
        statusStrip.TabIndex = 2;
        //
        // lblConnection
        //
        lblConnection.Name = "lblConnection";
        lblConnection.Size = new Size(120, 19);
        lblConnection.Text = "Disconnected";
        //
        // lblStatus
        //
        lblStatus.Name = "lblStatus";
        lblStatus.Size = new Size(400, 19);
        lblStatus.Spring = true;
        lblStatus.Text = "Ready. Connect to a MySQL server to begin.";
        lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        //
        // MainForm
        //
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1400, 820);
        mainSplit.Dock = DockStyle.Fill;
        mainSplit.Panel2.Controls.Add(rightSplit);
        Controls.Add(mainSplit);
        Controls.Add(statusStrip);
        MinimumSize = new Size(1080, 640);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        Text = "SQLSpark v2.1";
        mainSplit.Panel1.ResumeLayout(false);
        mainSplit.Panel2.ResumeLayout(false);
        mainSplit.ResumeLayout(false);
        rightSplit.Panel1.ResumeLayout(false);
        rightSplit.Panel2.ResumeLayout(false);
        rightSplit.ResumeLayout(false);
        statusStrip.ResumeLayout(false);
        statusStrip.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    private System.Windows.Forms.SplitContainer mainSplit;
    private System.Windows.Forms.SplitContainer rightSplit;
    private System.Windows.Forms.StatusStrip statusStrip;
    private System.Windows.Forms.ToolStripStatusLabel lblConnection;
    private System.Windows.Forms.ToolStripStatusLabel lblStatus;
}
