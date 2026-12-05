namespace GreenhouseDesk;

partial class WateringForm
{
    /// <summary>
    ///  Required designer variable.
    /// </summary>
    private System.ComponentModel.IContainer components = null;

    /// <summary>
    ///  Clean up any resources being used.
    /// </summary>
    /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    #region Windows Form Designer generated code

    /// <summary>
    ///  Required method for Designer support - do not modify
    ///  the contents of this method with the code editor.
    /// </summary>
    private void InitializeComponent()
    {
        Strip = new MenuStrip();
        FileItem = new ToolStripMenuItem();
        PlantsItem = new ToolStripMenuItem();
        HelpItem = new ToolStripMenuItem();
        Heading = new Label();
        ThirstyGroup = new GroupBox();
        PlantList = new ListBox();
        RoundGroup = new GroupBox();
        MinutesLabel = new Label();
        Minutes = new NumericUpDown();
        TankFirst = new CheckBox();
        SprayLabel = new Label();
        Spray = new TrackBar();
        Mornings = new RadioButton();
        Evenings = new RadioButton();
        ForecastLink = new LinkLabel();
        WaterButton = new Button();
        SkipButton = new Button();
        Status = new StatusStrip();
        StatusLabel = new ToolStripStatusLabel();
        Strip.SuspendLayout();
        ThirstyGroup.SuspendLayout();
        RoundGroup.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)Minutes).BeginInit();
        ((System.ComponentModel.ISupportInitialize)Spray).BeginInit();
        Status.SuspendLayout();
        SuspendLayout();
        //
        // Strip
        //
        Strip.Items.AddRange(new ToolStripItem[] { FileItem, PlantsItem, HelpItem });
        Strip.Location = new Point(0, 0);
        Strip.Name = "Strip";
        Strip.Size = new Size(480, 24);
        Strip.TabIndex = 0;
        //
        // FileItem
        //
        FileItem.Name = "FileItem";
        FileItem.Size = new Size(37, 20);
        FileItem.Text = "File";
        //
        // PlantsItem
        //
        PlantsItem.Name = "PlantsItem";
        PlantsItem.Size = new Size(51, 20);
        PlantsItem.Text = "Plants";
        //
        // HelpItem
        //
        HelpItem.Name = "HelpItem";
        HelpItem.Size = new Size(44, 20);
        HelpItem.Text = "Help";
        //
        // Heading
        //
        Heading.AutoSize = true;
        Heading.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        Heading.Location = new Point(12, 34);
        Heading.Name = "Heading";
        Heading.Size = new Size(184, 21);
        Heading.TabIndex = 1;
        Heading.Text = "This morning's watering";
        //
        // ThirstyGroup
        //
        ThirstyGroup.Controls.Add(PlantList);
        ThirstyGroup.Location = new Point(12, 64);
        ThirstyGroup.Name = "ThirstyGroup";
        ThirstyGroup.Size = new Size(220, 196);
        ThirstyGroup.TabIndex = 2;
        ThirstyGroup.TabStop = false;
        ThirstyGroup.Text = "Thirsty plants";
        //
        // PlantList
        //
        PlantList.FormattingEnabled = true;
        PlantList.ItemHeight = 15;
        PlantList.Items.AddRange(new object[] { "Basil, north bench", "Tomato, south bench", "Fern, shade bench", "Fig, south bench", "Mint, north bench", "Pepper, south bench", "Lavender, herb bed" });
        PlantList.Location = new Point(10, 24);
        PlantList.Name = "PlantList";
        PlantList.Size = new Size(200, 154);
        PlantList.TabIndex = 0;
        //
        // RoundGroup
        //
        RoundGroup.Controls.Add(Evenings);
        RoundGroup.Controls.Add(Mornings);
        RoundGroup.Controls.Add(Spray);
        RoundGroup.Controls.Add(SprayLabel);
        RoundGroup.Controls.Add(TankFirst);
        RoundGroup.Controls.Add(Minutes);
        RoundGroup.Controls.Add(MinutesLabel);
        RoundGroup.Location = new Point(244, 64);
        RoundGroup.Name = "RoundGroup";
        RoundGroup.Size = new Size(224, 196);
        RoundGroup.TabIndex = 3;
        RoundGroup.TabStop = false;
        RoundGroup.Text = "Watering round";
        //
        // MinutesLabel
        //
        MinutesLabel.AutoSize = true;
        MinutesLabel.Location = new Point(14, 28);
        MinutesLabel.Name = "MinutesLabel";
        MinutesLabel.Size = new Size(82, 15);
        MinutesLabel.TabIndex = 0;
        MinutesLabel.Text = "Minutes a pot";
        //
        // Minutes
        //
        Minutes.Location = new Point(126, 24);
        Minutes.Maximum = new decimal(new int[] { 30, 0, 0, 0 });
        Minutes.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
        Minutes.Name = "Minutes";
        Minutes.Size = new Size(84, 23);
        Minutes.TabIndex = 1;
        Minutes.Value = new decimal(new int[] { 4, 0, 0, 0 });
        //
        // TankFirst
        //
        TankFirst.AutoSize = true;
        TankFirst.Checked = true;
        TankFirst.CheckState = CheckState.Checked;
        TankFirst.Location = new Point(14, 60);
        TankFirst.Name = "TankFirst";
        TankFirst.Size = new Size(132, 19);
        TankFirst.TabIndex = 2;
        TankFirst.Text = "Rain tank water first";
        TankFirst.UseVisualStyleBackColor = true;
        //
        // SprayLabel
        //
        SprayLabel.AutoSize = true;
        SprayLabel.Location = new Point(14, 100);
        SprayLabel.Name = "SprayLabel";
        SprayLabel.Size = new Size(36, 15);
        SprayLabel.TabIndex = 3;
        SprayLabel.Text = "Spray";
        //
        // Spray
        //
        Spray.LargeChange = 1;
        Spray.Location = new Point(70, 90);
        Spray.Maximum = 5;
        Spray.Minimum = 1;
        Spray.Name = "Spray";
        Spray.Size = new Size(140, 45);
        Spray.TabIndex = 4;
        Spray.Value = 3;
        //
        // Mornings
        //
        Mornings.AutoSize = true;
        Mornings.Checked = true;
        Mornings.Location = new Point(14, 152);
        Mornings.Name = "Mornings";
        Mornings.Size = new Size(76, 19);
        Mornings.TabIndex = 5;
        Mornings.TabStop = true;
        Mornings.Text = "Mornings";
        Mornings.UseVisualStyleBackColor = true;
        //
        // Evenings
        //
        Evenings.AutoSize = true;
        Evenings.Location = new Point(112, 152);
        Evenings.Name = "Evenings";
        Evenings.Size = new Size(70, 19);
        Evenings.TabIndex = 6;
        Evenings.Text = "Evenings";
        Evenings.UseVisualStyleBackColor = true;
        //
        // ForecastLink
        //
        ForecastLink.AutoSize = true;
        ForecastLink.Location = new Point(12, 279);
        ForecastLink.Name = "ForecastLink";
        ForecastLink.Size = new Size(136, 15);
        ForecastLink.TabIndex = 4;
        ForecastLink.TabStop = true;
        ForecastLink.Text = "How long the tank lasts";
        ForecastLink.LinkClicked += OnForecast;
        //
        // WaterButton
        //
        WaterButton.Location = new Point(276, 272);
        WaterButton.Name = "WaterButton";
        WaterButton.Size = new Size(92, 28);
        WaterButton.TabIndex = 5;
        WaterButton.Text = "Water now";
        WaterButton.UseVisualStyleBackColor = true;
        WaterButton.Click += OnWater;
        //
        // SkipButton
        //
        SkipButton.Location = new Point(376, 272);
        SkipButton.Name = "SkipButton";
        SkipButton.Size = new Size(92, 28);
        SkipButton.TabIndex = 6;
        SkipButton.Text = "Skip today";
        SkipButton.UseVisualStyleBackColor = true;
        SkipButton.Click += OnSkip;
        //
        // Status
        //
        Status.Items.AddRange(new ToolStripItem[] { StatusLabel });
        Status.Location = new Point(0, 308);
        Status.Name = "Status";
        Status.Size = new Size(480, 22);
        Status.TabIndex = 7;
        //
        // StatusLabel
        //
        StatusLabel.Name = "StatusLabel";
        StatusLabel.Size = new Size(180, 17);
        StatusLabel.Text = "7 plants thirsty, 3 benches";
        //
        // WateringForm
        //
        AcceptButton = WaterButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(480, 330);
        Controls.Add(Status);
        Controls.Add(SkipButton);
        Controls.Add(WaterButton);
        Controls.Add(ForecastLink);
        Controls.Add(RoundGroup);
        Controls.Add(ThirstyGroup);
        Controls.Add(Heading);
        Controls.Add(Strip);
        MainMenuStrip = Strip;
        Name = "WateringForm";
        Text = "Greenhouse";
        Strip.ResumeLayout(false);
        Strip.PerformLayout();
        ThirstyGroup.ResumeLayout(false);
        RoundGroup.ResumeLayout(false);
        RoundGroup.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)Minutes).EndInit();
        ((System.ComponentModel.ISupportInitialize)Spray).EndInit();
        Status.ResumeLayout(false);
        Status.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private MenuStrip Strip;
    private ToolStripMenuItem FileItem;
    private ToolStripMenuItem PlantsItem;
    private ToolStripMenuItem HelpItem;
    private Label Heading;
    private GroupBox ThirstyGroup;
    private ListBox PlantList;
    private GroupBox RoundGroup;
    private Label MinutesLabel;
    private NumericUpDown Minutes;
    private CheckBox TankFirst;
    private Label SprayLabel;
    private TrackBar Spray;
    private RadioButton Mornings;
    private RadioButton Evenings;
    private LinkLabel ForecastLink;
    private Button WaterButton;
    private Button SkipButton;
    private StatusStrip Status;
    private ToolStripStatusLabel StatusLabel;
}
