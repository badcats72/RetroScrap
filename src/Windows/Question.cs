using System.Runtime.InteropServices;

namespace RetroScrap;

/// <summary>
/// Une question de la page (confirm, prompt), aux couleurs de l'application. Sans elle, WebView2 affiche une boîte grise
/// intitulée « 127.0.0.1:47613 ».
/// </summary>
internal sealed class Question : Form
{
    private readonly TextBox? _answer;

    private Question(string text, string? answer, bool cancel)
    {
        var (back, field, ink, line) = Look.IsLight
            ? (Color.White, Color.FromArgb(238, 240, 245), Color.FromArgb(27, 30, 38), Color.FromArgb(211, 216, 226))
            : (Color.FromArgb(23, 26, 34), Color.FromArgb(31, 35, 45), Color.FromArgb(236, 238, 243), Color.FromArgb(43, 48, 60));
        Text = "RetroScrap";
        Font = new Font("Segoe UI", 10);
        (BackColor, ForeColor) = (back, ink);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        (MinimizeBox, MaximizeBox, ShowInTaskbar, ShowIcon) = (false, false, false, false);
        StartPosition = FormStartPosition.CenterParent;
        (AutoSize, AutoSizeMode) = (true, AutoSizeMode.GrowAndShrink);

        int Px(int size) => LogicalToDeviceUnits(size);
        var page = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(Px(22), Px(20), Px(22), Px(18)) };
        page.Controls.Add(new Label { Text = text, AutoSize = true, UseMnemonic = false, MinimumSize = new Size(Px(320), 0), MaximumSize = new Size(Px(480), 0), Margin = new Padding(0, 0, 0, Px(18)) });
        if (answer is not null)
        {
            _answer = new TextBox { Text = answer, Width = Px(420), BackColor = field, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, Px(18)) };
            page.Controls.Add(_answer);
        }

        Button Choice(string label, DialogResult result, Color color, Color textColor, Color border)
        {
            var button = new Button
            {
                Text = label, DialogResult = result, AutoSize = true, MinimumSize = new Size(Px(104), Px(34)), FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = textColor,
                Margin = new Padding(Px(8), 0, 0, 0), Cursor = Cursors.Hand,
            };
            button.FlatAppearance.BorderColor = border;
            return button;
        }
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        var (red, green, blue) = Look.AccentColor;
        var accent = Color.FromArgb(red, green, blue);
        var ok = Choice("OK", DialogResult.OK, accent, Color.White, accent);
        buttons.Controls.Add(ok);
        AcceptButton = ok;
        if (cancel)
        {
            var no = Choice(Tr.T("Annuler"), DialogResult.Cancel, field, ink, line);
            buttons.Controls.Add(no);
            CancelButton = no;
        }
        else CancelButton = ok;
        page.Controls.Add(buttons);
        Controls.Add(page);
        Shown += (_, _) => { if (_answer is null) ok.Focus(); else { _answer.Focus(); _answer.SelectAll(); } };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTitle(this);
    }

    /// <summary>La réponse écrite (vide pour une simple question), ou null si elle est annulée.</summary>
    public static string? Ask(Form owner, string text, string? answer = null, bool cancel = true)
    {
        using var question = new Question(text, answer, cancel);
        return question.ShowDialog(owner) == DialogResult.OK ? question._answer?.Text ?? "" : null;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    /// <summary>Barre de titre sombre avec le thème sombre. Sans effet sur un Windows 10 trop ancien.</summary>
    public static void DarkTitle(Form window)
    {
        var dark = Look.IsLight ? 0 : 1;
        _ = DwmSetWindowAttribute(window.Handle, 20, ref dark, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
    }
}
