using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CercadorAutonoms;

/// <summary>Consulta totes les fonts. L'error d'una font no atura les altres.</summary>
public sealed class Cercador
{
    private readonly Configuracio _cfg;
    private readonly Puntuador _puntuador;
    private readonly HttpClient _http;
    private readonly Action<string> _progres;
    private readonly DateOnly _avui = DateOnly.FromDateTime(DateTime.Today);

    public Cercador(Configuracio cfg, Action<string> progres)
    {
        _cfg = cfg;
        _progres = progres;
        _puntuador = new Puntuador(cfg);
        _http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
        {
            Timeout = TimeSpan.FromSeconds(40)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; CercadorAutonoms/1.0)");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ca,es;q=0.8");
    }

    public async Task Executa(Memoria mem)
    {
        var trobats = new Dictionary<string, Ajut>();
        var revisades = new HashSet<string>();      // tots els codis BDNS vistos, seleccionats o no
        var resum = new List<ResumFont>();

        await Font("BDNS (totes les administracions)", resum, r => Bdns(mem, trobats, revisades, r));
        await Font("RAISC (Generalitat)", resum, r => Raisc(trobats, revisades, r));
        if (_cfg.Contractes.Url.Length > 0)
            await Font("Contractació pública de Catalunya", resum, r => Contractes(trobats, r));
        foreach (var f in _cfg.FontsExtra)
            await Font(f.Nom, resum, r => f.Tipus == "rss" ? Rss(f, trobats, r) : Pagina(f, trobats, r));

        // Si una font ha fallat, es conserva el que se'n sabia de la cerca anterior
        var fallades = resum.Where(r => r.Error != null).Select(r => r.Nom).ToHashSet();
        foreach (var clau in mem.Visibles)
            if (!trobats.ContainsKey(clau) && mem.Ajuts.TryGetValue(clau, out var antic) && fallades.Contains(antic.Font))
                trobats[clau] = antic;

        var avui = _avui.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var primeraCerca = mem.PrimerCop.Count == 0;
        foreach (var (clau, a) in trobats)
        {
            a.Nova = !primeraCerca && mem.PrimerCop.TryAdd(clau, avui);
            if (primeraCerca) mem.PrimerCop[clau] = avui;
            mem.Ajuts[clau] = a;
        }
        mem.Visibles = trobats.Keys.ToList();
        // Nomes es conserva en memoria el que encara es visible
        foreach (var clau in mem.Ajuts.Keys.Where(k => !trobats.ContainsKey(k)).ToList()) mem.Ajuts.Remove(clau);
        mem.Resum = resum;
        mem.DarreraCerca = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    private async Task Font(string nom, List<ResumFont> resum, Func<ResumFont, Task> accio)
    {
        var r = new ResumFont { Nom = nom };
        resum.Add(r);
        _progres(nom + "...");
        try { await accio(r); }
        catch (Exception e) { r.Error = e is TaskCanceledException ? "La web no ha respost a temps" : e.Message; }
    }

    // ---------------------------------------------------------------- BDNS

    private async Task Bdns(Memoria mem, Dictionary<string, Ajut> trobats, HashSet<string> revisades, ResumFont resum)
    {
        var desde = _avui.AddMonths(-_cfg.MesosEnrere).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var candidats = new Dictionary<string, Ajut>();
        // Primer Catalunya i l'Estat; despres, paraules concretes a tot Espanya
        var consultes = _cfg.ConsultesBdns.Select(c => (Nom: c.Key, Filtre: c.Value, Espanya: false))
            .Concat(_cfg.CerquesEspanya.Select(p =>
                (Nom: $"Espanya, «{p}»", Filtre: "descripcionTipoBusqueda=1&descripcion=" + Uri.EscapeDataString(p), Espanya: true)));
        foreach (var (nom, filtre, espanya) in consultes)
        {
            for (var pagina = 0; ; pagina++)
            {
                var url = $"{_cfg.UrlBdns}/api/convocatorias/busqueda?vpd=GE&order=fechaRecepcion&direccion=desc" +
                          $"&fechaDesde={Uri.EscapeDataString(desde)}&{filtre}&pageSize=100&page={pagina}";
                using var doc = await LlegeixJson(url);
                var arrel = doc.RootElement;
                _progres($"BDNS {nom}: pàgina {pagina + 1} de {Enter(arrel, "totalPages")}");
                foreach (var c in arrel.GetProperty("content").EnumerateArray())
                {
                    var codi = Text(c, "numeroConvocatoria");
                    if (codi == null || !revisades.Add(codi)) continue;
                    if (_puntuador.OrganExclos(Text(c, "nivel2"), Text(c, "nivel3"))) continue;
                    var castella = Text(c, "descripcion");
                    var catala = Text(c, "descripcionLeng");
                    var perfils = _puntuador.Puntua(castella, catala);
                    var concurs = Puntuador.EsConcurs(castella, catala);
                    if (espanya)
                    {
                        perfils = _puntuador.FiltraEspanya(perfils, concurs, castella, catala);
                    }
                    if (perfils.Count == 0) continue;
                    candidats[codi] = new Ajut
                    {
                        Clau = "BDNS-" + codi,
                        Font = resum.Nom,
                        Titol = TriaTitol(catala, castella),
                        Organ = Text(c, "nivel3") ?? Text(c, "nivel2") ?? "",
                        Publicacio = Text(c, "fechaRecepcion"),
                        Url = $"{_cfg.UrlBdns}/GE/es/convocatoria/{codi}",
                        Perfils = perfils,
                        Municipi = Puntuador.Municipi(Text(c, "nivel1"), Text(c, "nivel2")),
                        OrganComplet = Text(c, "nivel2") + " · " + Text(c, "nivel3"),
                        Local = Puntuador.Normalitza(Text(c, "nivel1")).Contains(" local "),
                        Estatal = Puntuador.Normalitza(Text(c, "nivel1")).Contains(" estado "),
                        Espanya = espanya,
                        Concurs = concurs
                    };
                }
                if (!arrel.TryGetProperty("last", out var darrera) || darrera.GetBoolean()) break;
                await Task.Delay(250);   // la BDNS limita les peticions per segon
            }
        }

        // La fitxa completa (terminis, pressupost, bases) nomes es demana per a les que han passat el filtre
        var n = 0;
        foreach (var (codi, a) in candidats)
        {
            _progres($"BDNS: fitxa {++n} de {candidats.Count}");
            if (mem.Ajuts.TryGetValue(a.Clau, out var antic) && DetallVigent(antic)) CopiaDetall(antic, a);
            else
            {
                try
                {
                    using var doc = await LlegeixJson($"{_cfg.UrlBdns}/api/convocatorias?vpd=GE&numConv={codi}");
                    OmpleDetall(a, doc.RootElement);
                }
                catch (Exception)
                {
                    if (antic?.DataDetall != null) CopiaDetall(antic, a);
                    else a.DetallPendent = true;   // es tornara a provar a la cerca seguent
                }
                await Task.Delay(200);
            }
            // Una convocatoria catalana trobada a la cerca de tot Espanya es tracta com a catalana
            if (a.Regions.Any(x => x.StartsWith("ES51", StringComparison.Ordinal))) a.Espanya = false;
            if (a.Estatal) a.Espanya = false;
            trobats[a.Clau] = a;
        }
        resum.Revisades = revisades.Count;
        resum.Seleccionades = trobats.Count;
        var pendents = trobats.Values.Count(a => a.DetallPendent);
        if (pendents > 0) resum.Error = $"No s'ha pogut llegir el termini de {pendents} convocatòries perquè la BDNS no ha respost. Torna a cercar d'aquí a uns minuts.";
    }

    /// <summary>Una fitxa tancada ja no canvia; les altres es rellegeixen cada setmana.</summary>
    private bool DetallVigent(Ajut a)
    {
        if (a.DataDetall == null) return false;
        if (Puntuador.Data(a.Fi) < _avui) return true;
        return Puntuador.Data(a.DataDetall) > _avui.AddDays(-7);
    }

    private static void CopiaDetall(Ajut de, Ajut a)
    {
        (a.Inici, a.Fi, a.FiSegonsText, a.TextTermini, a.ObertaPermanent, a.Pressupost, a.Instrument) =
            (de.Inici, de.Fi, de.FiSegonsText, de.TextTermini, de.ObertaPermanent, de.Pressupost, de.Instrument);
        a.Regions = de.Regions;
        (a.Tipus, a.Finalitat, a.Sectors, a.CodisSector, a.UrlBases, a.UrlSeu, a.UrlDiari, a.DataDetall) =
            (de.Tipus, de.Finalitat, de.Sectors, de.CodisSector, de.UrlBases, de.UrlSeu, de.UrlDiari, de.DataDetall);
    }

    private void OmpleDetall(Ajut a, JsonElement d)
    {
        a.Inici = Puntuador.Iso(Text(d, "fechaInicioSolicitud"));
        a.Fi = Puntuador.Iso(Text(d, "fechaFinSolicitud"));
        a.ObertaPermanent = d.TryGetProperty("abierto", out var o) && o.ValueKind == JsonValueKind.True;
        // El text del termini sovint esta copiat d'anys anteriors: nomes s'usa si no hi ha data de fi
        if (a.Fi == null)
        {
            var parts = new[] { Text(d, "textInicio"), Text(d, "textFin") }.Where(t => t != null);
            a.TextTermini = string.Join(" → ", parts);
            if (a.TextTermini.Length == 0) a.TextTermini = null;
            if (Puntuador.DataDinsText(Text(d, "textFin"), Puntuador.Data(a.Publicacio)) is { } fi)
            {
                a.Fi = fi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                a.FiSegonsText = true;
            }
        }
        a.Pressupost = d.TryGetProperty("presupuestoTotal", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDecimal() : null;
        a.Instrument = string.Join(", ", Llista(d, "instrumentos", "descripcion").Distinct());
        a.Regions = Llista(d, "regiones", "descripcion");
        a.Tipus = Text(d, "tipoConvocatoria");
        a.Finalitat = Text(d, "descripcionFinalidad");
        a.Sectors = Llista(d, "sectores", "descripcion");
        a.CodisSector = Llista(d, "sectores", "codigo");
        a.UrlBases = Web(Text(d, "urlBasesReguladoras"));
        a.UrlSeu = Web(Text(d, "sedeElectronica"));
        a.UrlDiari = Web(Llista(d, "anuncios", "url").FirstOrDefault());
        a.DataDetall = _avui.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- RAISC

    private async Task Raisc(Dictionary<string, Ajut> trobats, HashSet<string> revisades, ResumFont resum)
    {
        // Complement de la BDNS: enllac al DOGC i convocatories de la Generalitat que hi faltin
        const string camps = "codi_bdns,codi_raisc,t_tol_convocat_ria_catal,t_tol_convocat_ria_castell,objecte_de_la_convocat_ria," +
                             "entitat_oo_aa_o_departament_1,data_inici_presentaci_sol,data_fi_presentaci_sol,data_diari_oficial," +
                             "import_total_convocat_ria,url_diari_oficial,url_catala_bases_reg,tipus_de_convocat_ria,tipus_d_instument_ajut";
        var anyMinim = _avui.AddMonths(-_cfg.MesosEnrere).Year;
        if (_avui.Month > 3) anyMinim = _avui.Year;
        var on = $"any_de_la_convocat_ria>='{anyMinim}' AND (tipus_de_beneficiaris like '%PYME%' OR tipus_de_beneficiaris like '%Persones físiques%') AND administraci_='Autonòmica'";
        const int mida = 5000;
        for (var salt = 0; ; salt += mida)
        {
            var url = $"{_cfg.UrlRaisc}?$select={Uri.EscapeDataString(camps)}&$where={Uri.EscapeDataString(on)}&$order=codi_raisc&$limit={mida}&$offset={salt}";
            using var doc = await LlegeixJson(url);
            var files = 0;
            foreach (var f in doc.RootElement.EnumerateArray())
            {
                files++;
                resum.Revisades++;
                var codi = Text(f, "codi_bdns");
                var diari = Web(Text(f, "url_diari_oficial"));
                if (codi != null && trobats.TryGetValue("BDNS-" + codi, out var existent))
                {
                    existent.UrlDiari ??= diari;
                    continue;
                }
                if (codi != null && revisades.Contains(codi)) continue;   // ja descartada amb la BDNS

                var catala = Text(f, "t_tol_convocat_ria_catal");
                var objecte = Text(f, "objecte_de_la_convocat_ria");
                var perfils = _puntuador.Puntua(catala, Text(f, "t_tol_convocat_ria_castell"), objecte);
                if (perfils.Count == 0) continue;
                var a = new Ajut
                {
                    Clau = codi != null ? "BDNS-" + codi : "RAISC-" + Text(f, "codi_raisc"),
                    Font = resum.Nom,
                    Titol = objecte ?? catala ?? "(sense títol)",
                    Organ = Text(f, "entitat_oo_aa_o_departament_1") ?? "",
                    Publicacio = Puntuador.Iso(Text(f, "data_diari_oficial")),
                    Inici = Puntuador.Iso(Text(f, "data_inici_presentaci_sol")),
                    Fi = Puntuador.Iso(Text(f, "data_fi_presentaci_sol")),
                    Tipus = Text(f, "tipus_de_convocat_ria"),
                    Instrument = Text(f, "tipus_d_instument_ajut"),
                    UrlDiari = diari,
                    UrlBases = Web(Text(f, "url_catala_bases_reg")),
                    Url = codi != null ? $"{_cfg.UrlBdns}/GE/es/convocatoria/{codi}" : diari ?? "",
                    Perfils = perfils,
                    Concurs = Puntuador.EsConcurs(catala, objecte)
                };
                if (decimal.TryParse(Text(f, "import_total_convocat_ria"), NumberStyles.Number, CultureInfo.InvariantCulture, out var import))
                    a.Pressupost = import;
                trobats[a.Clau] = a;
                resum.Seleccionades++;
            }
            if (files < mida) break;
        }
    }

    // ---------------------------------------------------------------- contractes publics

    private async Task Contractes(Dictionary<string, Ajut> trobats, ResumFont resum)
    {
        const string camps = "denominacio,nom_organ,termini_presentacio_ofertes,data_publicacio_anunci,pressupost_licitacio_sense_1,procediment,codi_cpv,enllac_publicacio";
        var on = $"termini_presentacio_ofertes>='{_avui.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}T00:00:00' AND fase_publicacio='Anunci de licitació'";
        const int mida = 5000;
        for (var salt = 0; ; salt += mida)
        {
            var url = $"{_cfg.Contractes.Url}?$select={Uri.EscapeDataString(camps)}&$where={Uri.EscapeDataString(on)}&$order=:id&$limit={mida}&$offset={salt}";
            using var doc = await LlegeixJson(url);
            var files = 0;
            foreach (var f in doc.RootElement.EnumerateArray())
            {
                files++;
                resum.Revisades++;
                var enllac = f.TryGetProperty("enllac_publicacio", out var e) ? Web(Text(e, "url")) : null;
                if (enllac == null || trobats.ContainsKey(enllac)) continue;   // un contracte te una fila per lot
                var titol = Text(f, "denominacio");
                var perfils = _puntuador.PuntuaContracte(titol, Text(f, "codi_cpv"));
                if (perfils.Count == 0) continue;
                var a = new Ajut
                {
                    Clau = enllac, Font = resum.Nom, Contracte = true, Titol = titol ?? "(sense títol)",
                    Organ = Text(f, "nom_organ") ?? "", OrganComplet = Text(f, "nom_organ") ?? "",
                    Publicacio = Dia(Text(f, "data_publicacio_anunci")), Fi = Dia(Text(f, "termini_presentacio_ofertes")),
                    Tipus = Text(f, "procediment"), Url = enllac, Perfils = perfils
                };
                if (decimal.TryParse(Text(f, "pressupost_licitacio_sense_1"), NumberStyles.Number, CultureInfo.InvariantCulture, out var import))
                    a.Pressupost = import;
                trobats[enllac] = a;
                resum.Seleccionades++;
            }
            if (files < mida) break;
        }
    }

    private static string? Dia(string? dataHora) => dataHora is { Length: >= 10 } ? Puntuador.Iso(dataHora.Substring(0, 10)) : null;

    // ---------------------------------------------------------------- RSS i pagines

    private async Task Rss(FontExtra f, Dictionary<string, Ajut> trobats, ResumFont resum)
    {
        using var flux = new MemoryStream(await Baixa(f.Url));
        // XmlReader respecta la codificacio declarada (el BOE fa servir ISO-8859-1)
        using var lector = XmlReader.Create(flux, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        var doc = XDocument.Load(lector);
        var limit = _avui.AddDays(-_cfg.DiesNoticies);
        foreach (var item in doc.Descendants("item"))
        {
            resum.Revisades++;
            var data = DateTimeOffset.TryParse((string?)item.Element("pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? DateOnly.FromDateTime(d.DateTime) : (DateOnly?)null;
            if (data < limit) continue;
            AfegeixNoticia(f, trobats, resum, (string?)item.Element("title"), (string?)item.Element("link"),
                data?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }

    private static readonly Regex Enllac = new(@"<a\b[^>]*?href\s*=\s*[""']([^""']+)[""'][^>]*>(.*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled, TimeSpan.FromSeconds(10));
    private static readonly Regex Etiquetes = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Anys = new(@"\b20\d\d\b", RegexOptions.Compiled);
    private static readonly Regex ParaulaAjut = new(@" (ajut|ajud|ayud|subvenc|convocat|cupo|incentiu|incentiv)", RegexOptions.Compiled);

    private async Task Pagina(FontExtra f, Dictionary<string, Ajut> trobats, ResumFont resum)
    {
        var html = System.Text.Encoding.UTF8.GetString(await Baixa(f.Url));
        var vistos = new HashSet<string>();
        foreach (Match m in Enllac.Matches(html))
        {
            var titol = WebUtility.HtmlDecode(Etiquetes.Replace(m.Groups[2].Value, " "));
            titol = Regex.Replace(titol, @"\(\s*Obre en una nova finestra\s*\)|\s+", " ").Trim();
            if (titol.Length < 15 || !vistos.Add(titol)) continue;
            resum.Revisades++;
            // Nomes enllacos que parlin d'ajuts i que no siguin d'anys passats
            if (!ParaulaAjut.IsMatch(Puntuador.Normalitza(titol))) continue;
            var anys = Anys.Matches(titol).Cast<Match>().Select(x => int.Parse(x.Value, CultureInfo.InvariantCulture)).ToList();
            if (anys.Count > 0 && anys.Max() < _avui.Year) continue;
            if (!Uri.TryCreate(new Uri(f.Url), WebUtility.HtmlDecode(m.Groups[1].Value), out var url)) continue;
            AfegeixNoticia(f, trobats, resum, titol, url.ToString(), null);
        }
        if (resum.Revisades == 0) throw new InvalidOperationException("La pàgina no conté cap enllaç llegible (pot ser que hagi canviat)");
    }

    private void AfegeixNoticia(FontExtra f, Dictionary<string, Ajut> trobats, ResumFont resum, string? titol, string? url, string? data)
    {
        url = Web(url);
        if (url == null || string.IsNullOrWhiteSpace(titol) || trobats.ContainsKey(url)) return;
        var perfils = _puntuador.Puntua(titol);
        if (perfils.Count == 0) return;
        trobats[url] = new Ajut
        {
            Clau = url, Font = f.Nom, EsNoticia = true, Titol = titol.Trim(), Organ = f.Nom,
            Publicacio = data, Url = url, Perfils = perfils, Concurs = Puntuador.EsConcurs(titol)
        };
        resum.Seleccionades++;
    }

    // ---------------------------------------------------------------- utilitats

    private async Task<JsonDocument> LlegeixJson(string url)
    {
        // De tant en tant la BDNS retorna una pagina HTML amb codi 200: es reintenta amb espera creixent
        for (var intent = 1; ; intent++)
        {
            try { return JsonDocument.Parse(await Baixa(url)); }
            catch (Exception e) when (intent < 4 && e is (JsonException or HttpRequestException or TaskCanceledException))
            {
                await Task.Delay(1500 * intent);
            }
            catch (JsonException) { throw new InvalidOperationException("La web ha retornat una resposta que no és de dades"); }
        }
    }

    private async Task<byte[]> Baixa(string url)
    {
        using var resposta = await _http.GetAsync(url);
        if (!resposta.IsSuccessStatusCode)
            throw new HttpRequestException($"La web ha respost amb l'error {(int)resposta.StatusCode}");
        return await resposta.Content.ReadAsByteArrayAsync();
    }

    private static string TriaTitol(string? catala, string? castella)
    {
        var titol = catala is { Length: > 5 } ? catala : castella ?? "(sense títol)";
        return Regex.Replace(titol, @"\s+", " ").Trim();
    }

    private static string? Text(JsonElement e, string camp)
    {
        if (!e.TryGetProperty(camp, out var v)) return null;
        var t = v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null };
        return string.IsNullOrWhiteSpace(t) ? null : t.Trim();
    }

    private static int Enter(JsonElement e, string camp) =>
        e.TryGetProperty(camp, out var v) && v.TryGetInt32(out var n) ? n : 0;

    private static List<string> Llista(JsonElement e, string camp, string subcamp) =>
        e.TryGetProperty(camp, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => Text(x, subcamp)).Where(x => x != null).Select(x => x!).ToList()
            : new List<string>();

    /// <summary>Nomes accepta adreces http/https; descarta qualsevol altra cosa.</summary>
    private static string? Web(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http") ? u.ToString() : null;
}
