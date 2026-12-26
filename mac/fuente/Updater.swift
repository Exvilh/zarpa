import AppKit
import CryptoKit

/// Actualiza desde las versiones publicadas en GitHub, las mismas que las de Windows.
@MainActor enum Updater {
    static let package = "Zarpa-mac.zip"
    static let current = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0"
    struct Release { let version: String, url: URL, sum: String, size: Int }

    private struct Answer: Decodable { let tag_name: String; let assets: [Asset]; struct Asset: Decodable { let name, browser_download_url: String; let digest: String?; let size: Int } }

    static func check() async throws -> Release? {
        var q = URLRequest(url: URL(string: "https://api.github.com/repos/Exvilh/zarpa/releases/latest")!, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 20)
        q.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept"); q.setValue("Zarpa", forHTTPHeaderField: "User-Agent")
        let (d, h) = try await URLSession(configuration: .ephemeral).data(for: q), code = (h as? HTTPURLResponse)?.statusCode ?? 0
        if code == 404 { return nil } // aún no hay ninguna
        if code == 403 || code == 429 { throw URLError(.resourceUnavailable) } // GitHub atiende pocas preguntas por hora desde la misma dirección
        guard code == 200 else { throw URLError(.badServerResponse) }
        let a = try JSONDecoder().decode(Answer.self, from: d), v = a.tag_name.trimmingCharacters(in: CharacterSet(charactersIn: "v"))
        guard v.compare(current, options: .numeric) == .orderedDescending, let f = a.assets.first(where: { $0.name == package }), let s = f.digest, s.hasPrefix("sha256:"),
              let u = URL(string: f.browser_download_url), u.absoluteString.hasPrefix("https://github.com/") else { return nil }
        return Release(version: v, url: u, sum: String(s.dropFirst(7)), size: f.size)
    }

    /// Baja la versión nueva, comprueba que es la publicada y la deja puesta. Se estrena al volver a abrir.
    static func install(_ r: Release) async throws {
        let app = Bundle.main.bundleURL, fm = FileManager.default
        if app.path.contains("/AppTranslocation/") { throw Oops("mueve Zarpa a la carpeta Aplicaciones y ábrela desde allí") }
        guard fm.isWritableFile(atPath: app.deletingLastPathComponent().path) else { throw Oops("no tienes permiso para escribir en la carpeta donde está Zarpa") }
        let work = try fm.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: app, create: true)
        defer { try? fm.removeItem(at: work) }
        let (tmp, _) = try await URLSession(configuration: .ephemeral).download(from: r.url)
        let zip = work.appendingPathComponent(package)
        try fm.moveItem(at: tmp, to: zip)
        try await Task.detached {
            guard SHA256.hash(data: try Data(contentsOf: zip, options: .mappedIfSafe)).map({ String(format: "%02x", $0) }).joined() == r.sum.lowercased() else { throw Oops("la descarga ha llegado dañada") }
            try run("/usr/bin/ditto", "-x", "-k", zip.path, work.path)
            let new = work.appendingPathComponent("Zarpa.app")
            guard let b = Bundle(url: new), b.bundleIdentifier == Bundle.main.bundleIdentifier, b.infoDictionary?["CFBundleShortVersionString"] as? String == r.version else { throw Oops("la descarga no contiene el programa") }
            try run("/usr/bin/codesign", "--verify", "--deep", new.path)
            _ = try FileManager.default.replaceItemAt(app, withItemAt: new)
        }.value
    }

    nonisolated static func run(_ tool: String, _ args: String...) throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool); p.arguments = args; p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        try p.run(); p.waitUntilExit()
        if p.terminationStatus != 0 { throw Oops("no se ha podido preparar la versión nueva") }
    }

    /// Espera a que esta ventana se cierre y abre la versión nueva.
    static func restart() {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", "while kill -0 $0 2>/dev/null; do sleep 0.1; done; exec /usr/bin/open \"$1\" --args \"${@:2}\"", String(getpid()), Bundle.main.bundlePath] + CommandLine.arguments.dropFirst()
        try? p.run()
        NSApp.terminate(nil)
    }
}
