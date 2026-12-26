#:property PublishAot=false
// dotnet run pruebas/firma.cs -- <Candil.dll> <archivo.crx> <id> : la firma buena pasa y las alteradas no
using System.Reflection;
var m = Assembly.LoadFrom(Path.GetFullPath(args[0])).GetType("Candil.Extensions")!.GetMethod("VerifiedKey", BindingFlags.NonPublic | BindingFlags.Static)!;
var crx = File.ReadAllBytes(args[1]);
string? Key(byte[] b, string id) { try { return (string?)m.Invoke(null, [b, id]); } catch (TargetInvocationException) { return null; } }
bool Ok(byte[] b, string id) => Key(b, id) != null;
byte[] Edit(int at) { var b = (byte[])crx.Clone(); b[at] ^= 1; return b; }
// Un .crx lleva varias firmas y solo cuenta la del autor: tocar otra no cambia nada, pero nunca puede salir otra clave.
var good = Key(crx, args[2]); var size = 12 + (int)BitConverter.ToUInt32(crx, 8); int stopped = 0, same = 0, other = 0;
for (var i = 0; i < size; i += 7) { var k = Key(Edit(i), args[2]); if (k is null) stopped++; else if (k == good) same++; else other++; }
Console.WriteLine($"cabecera de {size} bytes: {stopped} alteraciones rechazadas, {same} en firmas ajenas, {other} con otra clave");
var r = new (string, bool)[] { ("auténtica", Ok(crx, args[2])), ("contenido alterado", !Ok(Edit(crx.Length / 2), args[2])), ("final alterado", !Ok(Edit(crx.Length - 3), args[2])), ("cabecera alterada", other == 0 && stopped > 0), ("otro identificador", !Ok(crx, new string('a', 32))), ("cortada", !Ok(crx[..20], args[2])), ("vacía", !Ok([], args[2])) };
foreach (var (n, ok) in r) Console.WriteLine((ok ? "bien  " : "MAL   ") + n);
return r.All(x => x.Item2) ? 0 : 1;
