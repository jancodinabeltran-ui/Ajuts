using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CercadorAutonoms;

/// <summary>Puntua textos segons les paraules de config.json i calcula l'estat del termini.</summary>
public sealed class Puntuador
{
    private readonly Dictionary<string, List<(string Text, int Punts)>> _perfils = new();
    private readonly Dictionary<string, List<(string Text, int Punts)>> _contractes = new();
    private readonly List<(string Text, int Punts)> _ajutsEspanya;
    private readonly Configuracio _cfg;

    public Puntuador(Configuracio cfg)
    {
        _cfg = cfg;
        foreach (var (id, perfil) in cfg.Perfils)
            _perfils[id] = Prepara(perfil.Paraules.Concat(cfg.ParaulesResten));
        foreach (var (id, perfil) in cfg.Contractes.Perfils)
            _contractes[id] = Prepara(perfil.Paraules);
        _ajutsEspanya = Prepara(cfg.AjutsEspanya.Select(p => new KeyValuePair<string, int>(p, 1)));
    }

    private static List<(string, int)> Prepara(IEnumerable<KeyValuePair<string, int>> paraules)
    {
        var llista = new List<(string, int)>();
        foreach (var (text, punts) in paraules)
        {
            // "=cartel" a la config vol dir paraula exacta
            var net = Normalitza(text).Trim();
            if (net.Length > 0) llista.Add((" " + net + (text[0] == '=' ? " " : ""), punts));
        }
        return llista;
    }

    private static Puntuacio Suma(string text, List<(string Text, int Punts)> paraules)
    {
        var p = new Puntuacio();
        foreach (var (paraula, valor) in paraules)
        {
            if (!text.Contains(paraula, StringComparison.Ordinal)) continue;
            p.Punts += valor;
            p.Motius.Add($"{paraula.Trim()} {valor:+0;-0}");
        }
        return p;
    }

    /// <summary>Fora de Catalunya: concursos de l'especialitat, i ajuts nomes si son expressament del tema (drons).</summary>
    public Dictionary<string, Puntuacio> FiltraEspanya(Dictionary<string, Puntuacio> perfils, bool concurs, params string?[] textos)
    {
        var text = Normalitza(string.Join(" ", textos));
        var expres = _ajutsEspanya.Any(p => text.Contains(p.Text, StringComparison.Ordinal));
        return perfils.Where(p => p.Key != "autonoms" && p.Value.Punts >= _cfg.PuntuacioEspanya && (concurs || expres && p.Key == "drons"))
            .ToDictionary(p => p.Key, p => p.Value);
    }

    public Dictionary<string, Puntuacio> PuntuaContracte(string? titol, string? cpv)
    {
        var text = Normalitza(titol);
        var codis = (cpv ?? "").Split(new[] { '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var resultat = new Dictionary<string, Puntuacio>();
        foreach (var (id, paraules) in _contractes)
        {
            var p = Suma(text, paraules);
            if (codis.Any(c => _cfg.Contractes.Perfils[id].Cpv.Any(x => c.StartsWith(x, StringComparison.Ordinal))))
            {
                p.Punts += 5;
                p.Motius.Add("tipus de servei +5");
            }
            if (p.Punts >= _cfg.Contractes.PuntuacioMinima) resultat[id] = p;
        }
        return resultat;
    }

    /// <summary>
    /// Moltes linies es convoquen cada any per les mateixes dates. Omple Previsio a les tancades,
    /// tret que el mateix organisme ja n'hagi publicat una de semblant mes tard.
    /// </summary>
    public static void Preveu(List<Ajut> ajuts, DateOnly avui)
    {
        foreach (var a in ajuts)
        {
            a.Previsio = null;
            if (a.Estat != "tancada" || a.Tipus?.StartsWith("Concurrencia", StringComparison.OrdinalIgnoreCase) != true) continue;
            if ((Data(a.Inici) ?? Data(a.Publicacio)) is not { } obertura) continue;
            var propera = obertura.AddMonths(12);
            while (propera < avui.AddDays(-45)) propera = propera.AddMonths(12);
            var paraules = Significatives(a.Titol);
            var renovada = ajuts.Any(b => b != a && b.Organ == a.Organ && !b.EsNoticia &&
                Data(b.Publicacio) > Data(a.Publicacio)?.AddDays(120) && Semblanca(paraules, Significatives(b.Titol)) >= 0.7);
            if (!renovada) a.Previsio = propera.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
    }

    private static HashSet<string> Significatives(string titol) =>
        Normalitza(titol).Split(' ').Where(p => p.Length > 3 && !char.IsDigit(p[0])).ToHashSet();

    private static double Semblanca(HashSet<string> a, HashSet<string> b) =>
        a.Count == 0 || b.Count == 0 ? 0 : (double)a.Count(b.Contains) / Math.Max(a.Count, b.Count);

    /// <summary>Minuscules, sense accents i amb un sol espai entre paraules.</summary>
    public static string Normalitza(string? text)
    {
        var sb = new StringBuilder(" ");
        foreach (var c in (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9' or '+') sb.Append(c);
            else if (sb[^1] != ' ') sb.Append(' ');
        }
        if (sb[^1] != ' ') sb.Append(' ');
        return sb.ToString();
    }

    /// <summary>Puntua el text per a cada perfil i retorna nomes els que arriben al minim.</summary>
    public Dictionary<string, Puntuacio> Puntua(params string?[] textos)
    {
        var text = Normalitza(string.Join(" ", textos));
        var resultat = new Dictionary<string, Puntuacio>();
        foreach (var (id, paraules) in _perfils)
        {
            var p = Suma(text, paraules);
            if (p.Punts >= _cfg.PuntuacioMinima) resultat[id] = p;
        }
        return resultat;
    }

    public bool OrganExclos(params string?[] nivells)
    {
        var organ = Normalitza(string.Join(" ", nivells));
        return _cfg.OrgansExclosos.Any(o => organ.Contains(Normalitza(o)));
    }

    public static bool EsConcurs(params string?[] textos)
    {
        var t = Normalitza(string.Join(" ", textos));
        return new[] { " concurs ", " concurso ", " premi ", " premis ", " premio ", " premios ", " certamen " }.Any(t.Contains);
    }

    /// <summary>Nom del municipi si la convocatoria es d'un ajuntament; null si es supramunicipal.</summary>
    public static string? Municipi(string? nivell1, string? nivell2)
    {
        if (!Normalitza(nivell1).Contains(" local ") || nivell2 == null) return null;
        var n = Normalitza(nivell2);
        return n.Contains(" diputaci") || n.Contains(" consell comarcal ") || n.Contains(" area metropolitana ") ? null : nivell2;
    }

    private static readonly string[] Mesos = { "gener|enero", "febrer|febrero", "marc|marzo", "abril", "maig|mayo", "juny|junio",
        "juliol|julio", "agost|agosto", "setembre|septiembre", "octubre", "novembre|noviembre", "desembre|diciembre" };
    private static readonly Regex DataNumeros = new(@"\b(\d{1,2})[/.-](\d{1,2})[/.-](20\d\d|\d\d)\b", RegexOptions.Compiled);
    private static readonly Regex DataLletres = new(@" (\d{1,2}) (?:de |d )?([a-z]+) (?:de |del )?(20\d\d) ", RegexOptions.Compiled);
    private static readonly Regex Durada = new(@" (\d{1,3}) dies | (\d{1,3}) dias ", RegexOptions.Compiled);

    /// <summary>
    /// Molts ajuntaments escriuen el termini en text ("Fins el 18 de setembre de 2026").
    /// Descarta dates anteriors a la publicacio: son textos copiats d'anys passats.
    /// </summary>
    public static DateOnly? DataDinsText(string? text, DateOnly? publicacio)
    {
        if (text == null) return null;
        DateOnly? darrera = null;
        void Prova(int any, int mes, int dia)
        {
            if (mes is < 1 or > 12 || dia < 1 || dia > DateTime.DaysInMonth(any, mes)) return;
            var d = new DateOnly(any, mes, dia);
            if (publicacio != null && d < publicacio) return;
            if (darrera == null || d > darrera) darrera = d;
        }
        foreach (Match m in DataNumeros.Matches(text))
        {
            var any = int.Parse(m.Groups[3].Value);
            Prova(any < 100 ? 2000 + any : any, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value));
        }
        foreach (Match m in DataLletres.Matches(Normalitza(text)))
        {
            var mes = Array.FindIndex(Mesos, x => x.Split('|').Contains(m.Groups[2].Value)) + 1;
            Prova(int.Parse(m.Groups[3].Value), mes, int.Parse(m.Groups[1].Value));
        }
        return darrera;
    }

    /// <summary>"Fins a 20 dies habils": segur que ha acabat quan ha passat la durada amb marge per publicar i festius.</summary>
    private static bool DuradaExhaurida(Ajut a, DateOnly avui)
    {
        var m = Durada.Match(Normalitza(a.TextTermini));
        if (!m.Success || Data(a.Publicacio) is not { } publicacio) return false;
        var dies = int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        return publicacio.AddDays(dies * 2 + 45) < avui;
    }

    public static string CalculaEstat(Ajut a, DateOnly avui)
    {
        if (a.EsNoticia) return "noticia";
        if (a.Contracte) return Data(a.Fi) >= avui ? "contracte" : "tancada";
        var inici = Data(a.Inici);
        var fi = Data(a.Fi);
        if (fi < avui) return "tancada";
        if (inici > avui) return "propera";
        // Els ajuntaments sovint deixen "abierto" marcat per sempre: sense data, als sis mesos no es dona per bo
        var permanent = a.ObertaPermanent && (!a.Local || Data(a.Publicacio) >= avui.AddDays(-183));
        if (permanent || fi >= avui) return "oberta";
        if (DuradaExhaurida(a, avui)) return "tancada";
        // Sense data de fi: si fa mes de sis mesos que es va publicar, es dona per tancada
        var referencia = inici ?? Data(a.Publicacio);
        return referencia < avui.AddDays(-183) ? "tancada" : "revisar";
    }

    /// <summary>Accepta aaaa-mm-dd (BDNS) i dd/mm/aaaa (RAISC). Null si no es una data.</summary>
    public static DateOnly? Data(string? text) =>
        DateOnly.TryParseExact((text ?? "").Trim(), new[] { "yyyy-MM-dd", "dd/MM/yyyy" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public static string? Iso(string? text) => Data(text)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
