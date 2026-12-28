namespace CercadorAutonoms;

public sealed class FontExtra
{
    public string Nom { get; set; } = "";
    public string Tipus { get; set; } = "";   // "rss" o "pagina"
    public string Url { get; set; } = "";
}

public sealed class PaginaWeb
{
    public string Carpeta { get; set; } = "";
    public string Lloc { get; set; } = "";
    public string Perfil { get; set; } = "";
}

public sealed class Lloc
{
    public string Nom { get; set; } = "";
    public List<string> Textos { get; set; } = new();   // amb "=" al davant, el municipi ha de ser exactament aquest
}

public sealed class Perfil
{
    public string Nom { get; set; } = "";
    public Dictionary<string, int> Paraules { get; set; } = new();
    public List<string> Cpv { get; set; } = new();      // nomes per als contractes publics
}

public sealed class ConfigContractes
{
    public string Url { get; set; } = "";
    public int PuntuacioMinima { get; set; } = 4;
    public Dictionary<string, Perfil> Perfils { get; set; } = new();
}

public sealed class Recurs
{
    public string Grup { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Text { get; set; } = "";
    public string Url { get; set; } = "";
    public List<string> Perfils { get; set; } = new();
    public string? Lloc { get; set; }
}

public sealed class Configuracio
{
    public int MesosEnrere { get; set; } = 12;
    public int PuntuacioMinima { get; set; } = 3;
    public int DiesNoticies { get; set; } = 60;
    public string UrlBdns { get; set; } = "";
    public string UrlRaisc { get; set; } = "";
    public Dictionary<string, string> ConsultesBdns { get; set; } = new();   // nom -> filtre
    public List<string> CerquesEspanya { get; set; } = new();
    public List<string> AjutsEspanya { get; set; } = new();
    public ConfigContractes Contractes { get; set; } = new();
    public List<Recurs> Recursos { get; set; } = new();
    public int PuntuacioEspanya { get; set; } = 5;
    public string Titol { get; set; } = "Cercador d'ajuts";
    public List<PaginaWeb> Pagines { get; set; } = new();
    public List<Lloc> Llocs { get; set; } = new();
    public List<string> OrgansExclosos { get; set; } = new();
    public Dictionary<string, Perfil> Perfils { get; set; } = new();
    public List<FontExtra> FontsExtra { get; set; } = new();
    public Dictionary<string, int> ParaulesResten { get; set; } = new();
}

/// <summary>Una convocatoria o noticia, ja puntuada i a punt per mostrar.</summary>
public sealed class Ajut
{
    public string Clau { get; set; } = "";          // "BDNS-123456" o l'URL
    public string Font { get; set; } = "";
    public bool EsNoticia { get; set; }
    public string Titol { get; set; } = "";
    public string Organ { get; set; } = "";
    public string? Publicacio { get; set; }         // dates sempre en format aaaa-mm-dd
    public string? Inici { get; set; }
    public string? Fi { get; set; }
    public string? TextTermini { get; set; }        // termini en text lliure, quan no hi ha data
    public bool ObertaPermanent { get; set; }       // camp "abierto" de la BDNS
    public decimal? Pressupost { get; set; }
    public string? Instrument { get; set; }         // subvencio, prestec, aval...
    public string? Tipus { get; set; }              // concurrencia competitiva, concessio directa...
    public string? Finalitat { get; set; }
    public List<string> Regions { get; set; } = new();
    public List<string> Sectors { get; set; } = new();
    public List<string> CodisSector { get; set; } = new();
    public string Url { get; set; } = "";
    public string? UrlBases { get; set; }
    public string? UrlSeu { get; set; }
    public string? UrlDiari { get; set; }
    public Dictionary<string, Puntuacio> Perfils { get; set; } = new();   // nomes els perfils on arriba al minim
    public string? Municipi { get; set; }           // nomes en convocatories d'un ajuntament
    public string OrganComplet { get; set; } = "";  // tots els nivells, per saber si es de prop
    public bool Local { get; set; }                 // ajuntament, consell comarcal o diputacio
    public bool Estatal { get; set; }               // de l'administracio de l'Estat
    public bool Contracte { get; set; }             // contracte public, no es un ajut
    public string? Previsio { get; set; }           // data probable de la propera edicio
    public bool Espanya { get; set; }               // de fora de Catalunya i no estatal
    public bool Concurs { get; set; }               // concurs o premi, en lloc d'un ajut
    public bool FiSegonsText { get; set; }          // la data de fi s'ha tret del text lliure
    public string Estat { get; set; } = "";         // oberta, propera, revisar, tancada, noticia
    public bool Nova { get; set; }
    public string? Vist { get; set; }               // primer dia que va sortir a la cerca
    public string? DataDetall { get; set; }         // quan es va llegir la fitxa completa
    public bool DetallPendent { get; set; }         // no s'ha pogut llegir la fitxa completa
}

public sealed class Puntuacio
{
    public int Punts { get; set; }
    public List<string> Motius { get; set; } = new();
}

/// <summary>Tot el que es guarda a dades/memoria.json entre cerques.</summary>
public sealed class Memoria
{
    public string? DarreraCerca { get; set; }
    public Dictionary<string, Ajut> Ajuts { get; set; } = new();
    public Dictionary<string, string> PrimerCop { get; set; } = new();   // clau -> data de la primera deteccio
    public List<string> Visibles { get; set; } = new();                  // resultat de la darrera cerca
    public List<ResumFont> Resum { get; set; } = new();
}

public sealed class ResumFont
{
    public string Nom { get; set; } = "";
    public int Revisades { get; set; }
    public int Seleccionades { get; set; }
    public string? Error { get; set; }
}

