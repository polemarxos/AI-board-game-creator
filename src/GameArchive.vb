Option Strict On
Option Infer On
Imports System.IO
Imports System.IO.Compression

''' <summary>A whole game in one .bgsgame file (a zip): rulebook, pictures, rules and build steps — to move it to
''' another PC or give it to a friend. The apps, extracted pages and history are left out (they are made again).</summary>
Public NotInheritable Class GameArchive
    Private Sub New()
    End Sub

    Public Shared Function KeyFiles(folder As String) As List(Of String)
        Return Directory.GetFiles(folder, "*.keystore", SearchOption.TopDirectoryOnly).Concat(Directory.GetFiles(folder, "*.jks", SearchOption.TopDirectoryOnly)).ToList()
    End Function

    ''' <summary>Returns the number of files written.</summary>
    Public Shared Function Export(folder As String, file As String, withKey As Boolean) As Integer
        Dim root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim keys = KeyFiles(root).Select(Function(k) Path.GetFullPath(k)).ToList()
        If IO.File.Exists(file) Then IO.File.Delete(file)
        Dim n = 0
        Using z = ZipFile.Open(file, ZipArchiveMode.Create)
            For Each f In Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                Dim full = Path.GetFullPath(f)
                Dim rel = full.Substring(root.Length + 1).Replace("\"c, "/"c)
                Dim top = rel.Split("/"c)(0).ToLowerInvariant()
                If top = "out" OrElse top = "build" OrElse top = "extracted" OrElse top = "history" Then Continue For
                If Not withKey AndAlso (keys.Any(Function(k) String.Equals(k, full, StringComparison.OrdinalIgnoreCase)) OrElse rel.ToLowerInvariant().Contains("keystore")) Then Continue For
                z.CreateEntryFromFile(full, rel, CompressionLevel.Optimal)
                n += 1
            Next
        End Using
        Return n
    End Function

    ''' <summary>Unpacks into a new folder in gamesDir (never outside it) and returns that folder.</summary>
    Public Shared Function Import(file As String, gamesDir As String) As String
        Dim baseName = GameProject.Slug(Path.GetFileNameWithoutExtension(file))
        If baseName = "" Then baseName = "game"
        Dim dest = Path.Combine(gamesDir, baseName), k = 2
        While Directory.Exists(dest) : dest = Path.Combine(gamesDir, baseName & "-" & k) : k += 1 : End While
        Using z = ZipFile.OpenRead(file)
            If Not z.Entries.Any(Function(en) en.FullName = "project.json") Then Throw New InvalidDataException("This file is not a Board Game Studio game (no project.json).")
            Directory.CreateDirectory(dest)
            Dim root = Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
            For Each en In z.Entries
                If en.FullName.EndsWith("/") Then Continue For
                Dim target = Path.GetFullPath(Path.Combine(dest, en.FullName))
                If Not target.StartsWith(root, StringComparison.OrdinalIgnoreCase) Then Continue For ' never outside the game folder
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                en.ExtractToFile(target, True)
            Next
        End Using
        Return dest
    End Function
End Class
