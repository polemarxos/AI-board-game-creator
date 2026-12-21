Option Strict On
Option Infer On
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Keeps the AI's answers of a build (in the game's autobuild\ai-answers folder). When the same question is asked
''' again — the same rulebook, the same picture, the same AI — the saved answer is used at once instead of asking the AI.
''' So running a build again only redoes the steps whose input changed. Only switched on for the reading steps
''' (not for fix rounds or requests to change something, where a new answer is wanted).</summary>
Public Class CachedAiEngine
    Inherits AiEngine
    Public ReadOnly Inner As AiEngine
    Private ReadOnly dir As String
    ''' <summary>Off = every question goes to the AI (and nothing is saved).</summary>
    Public Enabled As Boolean = True
    Public Hits, Misses As Integer

    Public Sub New(inner As AiEngine, folder As String)
        Me.Inner = inner : dir = folder
    End Sub
    Public Overrides ReadOnly Property Name As String
        Get
            Return Inner.Name
        End Get
    End Property
    Public Overrides Sub FreePictureMemory()
        Inner.FreePictureMemory()
    End Sub
    Public Overrides ReadOnly Property CanSee As Boolean
        Get
            Return Inner.CanSee
        End Get
    End Property
    Public Overrides ReadOnly Property ContextChars As Integer
        Get
            Return Inner.ContextChars
        End Get
    End Property

    Public Overrides Async Function AskAsync(system As String, user As String, schemaJson As String, imageFile As String,
                                             onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        If Not Enabled Then Return Await Inner.AskAsync(system, user, schemaJson, imageFile, onToken, ct)
        Dim key = KeyOf(Inner.Name, system, user, schemaJson, imageFile)
        Dim f = Path.Combine(dir, key & ".txt")
        If File.Exists(f) Then
            Dim saved = File.ReadAllText(f, Encoding.UTF8)
            If saved.Trim() <> "" Then
                Hits += 1
                onToken?.Invoke(saved)
                Return saved
            End If
        End If
        Misses += 1
        Dim ans = Await Inner.AskAsync(system, user, schemaJson, imageFile, onToken, ct)
        If Not String.IsNullOrWhiteSpace(ans) Then
            Try
                Directory.CreateDirectory(dir)
                File.WriteAllText(f, ans, Encoding.UTF8)
            Catch
            End Try
        End If
        Return ans
    End Function

    Friend Shared Function KeyOf(engineName As String, system As String, user As String, schema As String, imageFile As String) As String
        Using h = SHA256.Create()
            Dim sb As New StringBuilder()
            sb.Append(engineName).Append(ChrW(1)).Append(system).Append(ChrW(1)).Append(user).Append(ChrW(1)).Append(If(schema, "<none>")).Append(ChrW(1))
            Dim bytes = Encoding.UTF8.GetBytes(sb.ToString())
            h.TransformBlock(bytes, 0, bytes.Length, Nothing, 0)
            If Not String.IsNullOrEmpty(imageFile) AndAlso File.Exists(imageFile) Then
                Dim img = File.ReadAllBytes(imageFile)
                h.TransformBlock(img, 0, img.Length, Nothing, 0)
            End If
            h.TransformFinalBlock(Array.Empty(Of Byte)(), 0, 0)
            Return BitConverter.ToString(h.Hash, 0, 16).Replace("-", "").ToLowerInvariant()
        End Using
    End Function

    ''' <summary>Deletes the saved answers of a game (the next build asks the AI everything again).</summary>
    Public Shared Sub Forget(folder As String)
        Try
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch
        End Try
    End Sub
End Class
