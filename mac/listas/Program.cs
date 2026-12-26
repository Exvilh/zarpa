using System.Net;
using System.Text;
using Zarpa;

// zarpa-listas <carpeta de salida> [carpeta con las listas ya bajadas]
Console.OutputEncoding = Encoding.UTF8;
var dir = args[0];
if (Directory.Exists(dir)) Directory.Delete(dir, true);
Dictionary<string, string> texts;
if (args.Length > 1) texts = Filters.Lists.ToDictionary(l => l.Name, l => File.ReadAllText(Path.Combine(args[1], l.Name + ".txt")));
else
{
    using var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(60) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("filter-list-updater");
    var got = await Task.WhenAll(Filters.Lists.Select(async l => (l.Name, Text: await http.GetStringAsync(l.Url))));
    foreach (var (n, t) in got) if (t.Length < 20_000 || t[0] is not ('!' or '[')) throw new InvalidDataException($"la lista «{n}» ha llegado incompleta");
    texts = got.ToDictionary(x => x.Name, x => x.Text);
}
// Qué selectores entiende el motor lo comprueba cada página al aplicarlos.
var f = await Filters.CompileAsync(texts, dir, l => Task.FromResult(Enumerable.Repeat(true, l.Count).ToArray()));
WebKit.Convert(dir, f.Stats);
foreach (var s in new[] { "red.json", "generico.css", "singenerico.txt" }) File.Delete(Path.Combine(dir, s));
File.WriteAllText(Path.Combine(dir, "formato.txt"), "m1"); // el que espera Shield.swift
File.WriteAllText(Path.Combine(dir, "fecha.txt"), DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")); // lo último: sin fecha, la carpeta no se usa
foreach (var (k, n) in f.Stats) Console.WriteLine($"{n,8} {k}");
