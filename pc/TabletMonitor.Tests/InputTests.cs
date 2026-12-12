using System.Drawing;
using TabletMonitor;

namespace TabletMonitor.Tests;

public class InputTests
{
    static readonly Rectangle Monitor = new(-1280, -100, 1280, 800);
    readonly TouchContacts _contacts = new();

    static Touch Down(float x, float y, byte id = 0) => new(id, TouchState.Down, x, y);
    static Touch Move(float x, float y, byte id = 0) => new(id, TouchState.Move, x, y);
    static Touch Up(float x, float y, byte id = 0) => new(id, TouchState.Up, x, y);

    // un gruppo tra [] è un'iniezione: tutti i contatti vivi in quel momento
    static string Text(IReadOnlyList<Contact[]> frames) => string.Join(" ", frames.Select(f =>
        "[" + string.Join(" ", f.Select(c => $"{c.Id}:{c.Flags switch
        {
            0x10006 => "giù",
            0x20006 => "su-schermo",
            0x40000 => "su",
            0x48000 => "annullato",
            _ => c.Flags.ToString("x"),
        }}@{c.Point.X},{c.Point.Y}")) + "]"));

    string Play(params Touch[] events) => string.Join(" ", events.Select(t => Text(_contacts.Handle(t, Monitor))).Where(s => s != ""));

    [Fact]
    public void Un_tocco_e_un_contatto_che_scende_e_si_alza_sul_monitor_giusto() => Assert.Equal(
        "[0:giù@-1280,-100] [0:su@-1280,-100]", Play(Down(0, 0), Up(0, 0)));

    [Fact]
    public void Ogni_iniezione_porta_tutte_le_dita()
    {
        Play(Down(0, 0));
        Assert.Equal("[0:su-schermo@-1280,-100 1:giù@-1,699]", Play(Down(1, 1, 1)));
        Assert.Equal("[0:su-schermo@-1,699 1:su-schermo@-1,699]", Play(Move(1, 1)));
    }

    [Fact]
    public void Se_il_dito_si_alza_altrove_prima_ci_si_sposta()
    {
        // Windows rifiuta un "su" in un punto diverso dall'ultimo comunicato
        Play(Down(0, 0));
        Assert.Equal("[0:su-schermo@-1,699] [0:su@-1,699]", Play(Up(1, 1)));
        Assert.False(_contacts.FingersDown);
    }

    [Fact]
    public void Un_dito_fermo_va_ripetuto_o_Windows_lo_annulla()
    {
        Assert.Empty(_contacts.Tick());
        Play(Down(0, 0));
        Assert.True(_contacts.FingersDown);
        Assert.Equal("[0:su-schermo@-1280,-100]", Text(_contacts.Tick()));
    }

    [Fact]
    public void Annullare_o_disconnettere_alza_tutte_le_dita()
    {
        Play(Down(0, 0), Down(1, 1, 1));
        Assert.Equal("[0:annullato@-1280,-100 1:annullato@-1,699]", Play(new Touch(0, TouchState.Cancel, 0, 0)));
        Assert.Empty(_contacts.Release());
    }

    [Fact]
    public void Ignora_dita_sconosciute_e_oltre_la_decima()
    {
        Assert.Equal("", Play(Move(0, 0), Up(0, 0)));
        for (byte id = 0; id < 10; id++) Play(Down(0, 0, id));
        Assert.Equal("", Play(Down(0, 0, 10)));
    }

    [Fact]
    public void Finito_il_tocco_il_cursore_torna_dov_era()
    {
        var home = new CursorHome();
        home.Save(new Point(10, 20));
        home.Save(new Point(999, 999));                  // un secondo tocco subito dopo: vale il primo
        Assert.Null(home.Due(fingersDown: true, 1000));
        Assert.Null(home.Due(fingersDown: false, 2000)); // da qui parte l'attesa
        Assert.Null(home.Due(fingersDown: false, 2099));
        Assert.Equal(new Point(10, 20), home.Due(fingersDown: false, 2100));
        Assert.Null(home.Due(fingersDown: false, 3000));
    }

    [Fact]
    public void La_struttura_del_touch_ha_la_dimensione_che_Windows_accetta() =>
        Assert.Equal(IntPtr.Size == 8 ? 152 : 144, Input.StructSize);

    [Fact]
    public void Legge_il_messaggio_touch() => Assert.Equal(
        new Touch(1, TouchState.Up, 0.5f, 2f),
        Touch.Parse([1, 2, 0x3f, 0, 0, 0, 0x40, 0, 0, 0]));
}
