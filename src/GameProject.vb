Option Strict On
Option Infer On
Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>A Studio project folder:
'''   project.json   — app name, package, version, signing
'''   sources\       — the rulebooks, card sheets and photos you added
'''   extracted\     — text and page images made from the sources
'''   game\          — what goes into the app: game.json, img\, rules\ (rulebook pages), custom.js
'''   out\           — finished APK files</summary>
Public Class GameProject
    Public Folder As String = ""
    Public Name As String = "My Game"
    Public PackageId As String = "com.boardgames.mygame"
    Public VersionName As String = "1.0"
    Public VersionCode As Integer = 1
    Public Orientation As String = "portrait"
    Public KeystoreFile As String = "release.keystore"
    Public KeyAlias As String = "game"
    Public KeyPass As String = ""
    Public Icon As String = ""
    Public Notes As String = ""

    Public ReadOnly Property ProjectFile As String
        Get
            Return Path.Combine(Folder, "project.json")
        End Get
    End Property
    Public ReadOnly Property SourcesDir As String
        Get
            Return Path.Combine(Folder, "sources")
        End Get
    End Property
    Public ReadOnly Property ExtractedDir As String
        Get
            Return Path.Combine(Folder, "extracted")
        End Get
    End Property
    Public ReadOnly Property GameDir As String
        Get
            Return Path.Combine(Folder, "game")
        End Get
    End Property
    Public ReadOnly Property GameFile As String
        Get
            Return Path.Combine(GameDir, "game.json")
        End Get
    End Property
    Public ReadOnly Property ImgDir As String
        Get
            Return Path.Combine(GameDir, "img")
        End Get
    End Property
    Public ReadOnly Property OutDir As String
        Get
            Return Path.Combine(Folder, "out")
        End Get
    End Property

    Public Shared Function Slug(s As String) As String
        Dim t = Regex.Replace(s.ToLowerInvariant().Normalize(Text.NormalizationForm.FormD), "[^a-z0-9]+", "")
        If t.Length = 0 Then t = "game"
        If Char.IsDigit(t(0)) Then t = "g" & t
        Return If(t.Length > 30, t.Substring(0, 30), t)
    End Function

    ' a random password for a new signing key (before 1.13 it was the game's short name + the year, easy to guess)
    Public Shared Function NewKeyPass() As String
        Const chars = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"
        Dim b(19) As Byte
        Using r = Security.Cryptography.RandomNumberGenerator.Create() : r.GetBytes(b) : End Using
        Return New String(b.Select(Function(x) chars(x Mod chars.Length)).ToArray())
    End Function

    Public Shared Function Create(folder As String, name As String) As GameProject
        Dim p As New GameProject With {.Folder = folder, .Name = name}
        Dim sl = Slug(name)
        p.PackageId = "com.boardgames." & sl
        p.KeyAlias = sl
        p.KeyPass = NewKeyPass()
        For Each d In {p.SourcesDir, p.ExtractedDir, p.GameDir, p.ImgDir, Path.Combine(p.GameDir, "rules"), p.OutDir}
            Directory.CreateDirectory(d)
        Next
        If Not File.Exists(p.GameFile) Then
            Dim g = Json.NewObj("format", "bgs-1", "id", sl, "title", Json.NewObj("en", name, "el", name),
                                "players", Json.NewObj("min", 2.0, "max", 4.0),
                                "theme", Json.NewObj("music", "calm", "bg", "#20263a", "accent", "#e3b04b", "cardRatio", 1.4),
                                "zones", New List(Of Object) From {
                                    Json.NewObj("id", "deck", "scope", "shared", "show", "count", "label", Json.NewObj("en", "Deck", "el", "Τράπουλα")),
                                    Json.NewObj("id", "discard", "scope", "shared", "show", "all", "layout", "pile", "label", Json.NewObj("en", "Discard", "el", "Απορρίψεις")),
                                    Json.NewObj("id", "hand", "scope", "player", "show", "owner", "layout", "hand", "label", Json.NewObj("en", "Hand", "el", "Χέρι"))},
                                "cards", New List(Of Object),
                                "setup", New List(Of Object) From {Json.NewObj("op", "shuffle", "zone", "deck"), Json.NewObj("op", "deal", "from", "deck", "to", "hand", "count", 5.0)},
                                "turn", New List(Of Object) From {Json.NewObj("op", "move", "from", "deck", "to", "hand")},
                                "end", Json.NewObj("when", "count('deck') == 0", "winners", "best(players(), p => count('hand', p))"))
            File.WriteAllText(p.GameFile, Json.Stringify(g))
        End If
        p.Save()
        Return p
    End Function

    Public Shared Function Load(folder As String) As GameProject
        Dim p As New GameProject With {.Folder = folder}
        Dim d = Json.Obj(Json.Parse(File.ReadAllText(p.ProjectFile)))
        p.Name = Json.Str(d, "name", p.Name)
        p.PackageId = Json.Str(d, "package", p.PackageId)
        p.VersionName = Json.Str(d, "versionName", p.VersionName)
        p.VersionCode = CInt(Json.Num(d, "versionCode", 1))
        p.Orientation = Json.Str(d, "orientation", p.Orientation)
        p.KeystoreFile = Json.Str(d, "keystore", p.KeystoreFile)
        p.KeyAlias = Json.Str(d, "keyAlias", p.KeyAlias)
        p.KeyPass = Json.Str(d, "keyPass", p.KeyPass)
        p.Icon = Json.Str(d, "icon")
        p.Notes = Json.Str(d, "notes")
        For Each sd In {p.SourcesDir, p.ExtractedDir, p.GameDir, p.ImgDir, p.OutDir}
            Directory.CreateDirectory(sd)
        Next
        Return p
    End Function

    Public Sub Save()
        If Not Directory.Exists(Folder) Then Return ' the folder was deleted outside the Studio
        Dim d = Json.NewObj("name", Name, "package", PackageId, "versionName", VersionName, "versionCode", CDbl(VersionCode),
                            "orientation", Orientation, "keystore", KeystoreFile, "keyAlias", KeyAlias, "keyPass", KeyPass,
                            "icon", Icon, "notes", Notes, "studio", "Board Game Studio 1.0")
        File.WriteAllText(ProjectFile, Json.Stringify(d))
    End Sub

    Public Function ReadGame() As Dictionary(Of String, Object)
        Return Json.Obj(Json.Parse(File.ReadAllText(GameFile)))
    End Function

    Public Sub WriteGame(g As Dictionary(Of String, Object))
        File.WriteAllText(GameFile, Json.Stringify(g))
    End Sub

    ''' <summary>Copies a source file into sources\ (keeps the original untouched) and returns the copy.</summary>
    Public Function AddSource(file As String) As String
        Directory.CreateDirectory(SourcesDir)
        Dim dst = Path.Combine(SourcesDir, Path.GetFileName(file))
        If Not String.Equals(Path.GetFullPath(file), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase) Then IO.File.Copy(file, dst, True)
        If Path.GetExtension(dst).ToLowerInvariant() = ".zip" Then
            Dim dir = Path.Combine(SourcesDir, Path.GetFileNameWithoutExtension(dst))
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
            IO.Compression.ZipFile.ExtractToDirectory(dst, dir)
        End If
        Return dst
    End Function

    Public Function Sources() As List(Of String)
        If Not Directory.Exists(SourcesDir) Then Return New List(Of String)
        Return Directory.GetFiles(SourcesDir, "*.*", SearchOption.AllDirectories).
            Where(Function(f) {".pdf", ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".txt", ".md", ".docx"}.Contains(Path.GetExtension(f).ToLowerInvariant())).
            OrderBy(Function(f) f, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>Path relative to the game folder with forward slashes (what game.json uses).</summary>
    Public Function GameRel(file As String) As String
        Dim full = Path.GetFullPath(file)
        Dim root = Path.GetFullPath(GameDir).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        If full.StartsWith(root, StringComparison.OrdinalIgnoreCase) Then Return full.Substring(root.Length).Replace("\"c, "/"c)
        Return Path.GetFileName(file)
    End Function
End Class
