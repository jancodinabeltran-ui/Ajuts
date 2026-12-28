using System.Globalization;
using CercadorAutonoms;

// Us: dotnet run --project cercador -- <carpeta arrel del repositori>
// Llegeix config.json i dades/memoria.json, fa la cerca i deixa la web a la carpeta "web"
var arrel = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var fitxerMemoria = Path.Combine(arrel, "dades", "memoria.json");
var web = Path.Combine(arrel, "web");

var config = Json.Converteix<Configuracio>(File.ReadAllText(Path.Combine(arrel, "config.json")));
var memoria = File.Exists(fitxerMemoria) ? Json.Converteix<Memoria>(File.ReadAllText(fitxerMemoria)) : new Memoria();

var darrerPas = "";
await new Cercador(config, pas =>
{
    // Al registre de GitHub nomes hi surt un pas de cada tipus, no cada fitxa
    var nom = pas.Split(':')[0];
    if (nom != darrerPas) Console.WriteLine(nom);
    darrerPas = nom;
}).Executa(memoria);

foreach (var r in memoria.Resum)
    Console.WriteLine($"{r.Nom}: {r.Revisades} revisades, {r.Seleccionades} seleccionades{(r.Error == null ? "" : " - ERROR: " + r.Error)}");
if (memoria.Visibles.Count == 0)
{
    Console.WriteLine("::error::Cap font no ha respost i no hi ha dades anteriors. No es publica res.");
    return 1;
}

Directory.CreateDirectory(Path.GetDirectoryName(fitxerMemoria)!);
File.WriteAllText(fitxerMemoria, Json.Escriu(memoria, sagnat: true));

var avui = DateOnly.FromDateTime(DateTime.Today);
var ajuts = memoria.Visibles.Where(memoria.Ajuts.ContainsKey).Select(c => memoria.Ajuts[c]).ToList();
foreach (var a in ajuts)
{
    a.Estat = Puntuador.CalculaEstat(a, avui);
    a.Vist = memoria.PrimerCop.GetValueOrDefault(a.Clau);
}
Puntuador.Preveu(ajuts, avui);

if (Directory.Exists(web)) Directory.Delete(web, true);
Directory.CreateDirectory(web);
File.WriteAllText(Path.Combine(web, "dades.json"), Json.Escriu(new
{
    memoria.DarreraCerca,
    memoria.Resum,
    DataBase = memoria.PrimerCop.Values.Min(),   // el primer dia tot es nou: no es marca com a novetat
    config.Titol, config.Llocs, config.Recursos,
    Perfils = config.Perfils.Select(p => new { Id = p.Key, p.Value.Nom }),
    // Els camps que la pagina no fa servir no es publiquen, per anar mes rapid al mobil
    Ajuts = ajuts.Select(a => new
    {
        a.Clau, a.EsNoticia, a.Contracte, a.Titol, a.Organ, a.OrganComplet, a.Municipi, a.Local, a.Estatal, a.Espanya, a.Concurs,
        a.Publicacio, a.Inici, a.Fi, a.FiSegonsText, a.TextTermini, a.ObertaPermanent, a.DetallPendent, a.Pressupost, a.Instrument,
        a.Url, a.UrlBases, a.UrlSeu, a.UrlDiari, a.Estat, a.Previsio, a.Vist, a.Perfils
    })
}));

var plantilla = Path.Combine(arrel, "plantilla");
var html = File.ReadAllText(Path.Combine(plantilla, "pagina.html"));
foreach (var p in config.Pagines)
{
    var carpeta = Path.Combine(web, p.Carpeta);
    Directory.CreateDirectory(carpeta);
    File.WriteAllText(Path.Combine(carpeta, "index.html"), html.Replace("/*INICI*/null", Json.Escriu(p)));
    // El manifest permet afegir la pagina a la pantalla d'inici del mobil amb icona i nom
    File.WriteAllText(Path.Combine(carpeta, "manifest.webmanifest"), Json.Escriu(new
    {
        name = config.Titol, short_name = "Ajuts", lang = "ca", start_url = "./", scope = "./", display = "standalone",
        background_color = "#ffffff", theme_color = "#1C1B22",
        icons = new[] { new { src = "../icona-192.png", sizes = "192x192", type = "image/png" }, new { src = "../icona-512.png", sizes = "512x512", type = "image/png" } }
    }));
}
foreach (var f in Directory.GetFiles(plantilla).Where(f => Path.GetFileName(f) != "pagina.html"))
    File.Copy(f, Path.Combine(web, Path.GetFileName(f)));

Console.WriteLine($"Web generada amb {ajuts.Count} resultats el {avui.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}");
var bdns = memoria.Resum[0];
if (bdns.Error != null) Console.WriteLine("::warning::La BDNS ha donat problemes: " + bdns.Error);
return 0;
