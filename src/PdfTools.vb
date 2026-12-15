Option Strict On
Option Infer On
Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>PDF work through Poppler (pdftotext, pdftoppm, pdfimages, pdfinfo) and optional Tesseract OCR.</summary>
Public Class PdfTools
    Private ReadOnly s As AppSettings
    Public Property Log As Action(Of String)

    Public Sub New(settings As AppSettings)
        s = settings
    End Sub

    Private Function Tool(name As String) As String
        If s.PopplerPath = "" Then Throw New Exception("Poppler is not set up. Open Settings → Tools and press 'Download Poppler'.")
        Dim e = ToolRunner.Exe(s.PopplerPath, name)
        If e = "" Then Throw New Exception(name & " was not found in " & s.PopplerPath)
        Return e
    End Function

    Public Function PageCount(pdf As String) As Integer
        Dim r = ToolRunner.Run(Tool("pdfinfo"), ToolRunner.Q(pdf))
        Dim m = Regex.Match(r.Output, "Pages:\s+(\d+)")
        Return If(m.Success, Integer.Parse(m.Groups(1).Value), 0)
    End Function

    ''' <summary>Text of the whole PDF with the page layout kept. Pages are separated by form feeds.</summary>
    Public Function ExtractText(pdf As String, outTxt As String) As String
        Directory.CreateDirectory(Path.GetDirectoryName(outTxt))
        Dim r = ToolRunner.Run(Tool("pdftotext"), "-layout -enc UTF-8 " & ToolRunner.Q(pdf) & " " & ToolRunner.Q(outTxt), Nothing, Log)
        If Not r.Ok OrElse Not File.Exists(outTxt) Then Throw New Exception("pdftotext failed: " & r.Output)
        Return File.ReadAllText(outTxt)
    End Function

    ''' <summary>Renders pages to PNG files page-001.png … (first/last are 1-based, 0 = all).</summary>
    Public Function RenderPages(pdf As String, outDir As String, dpi As Integer, Optional first As Integer = 0, Optional last As Integer = 0) As List(Of String)
        Directory.CreateDirectory(outDir)
        Dim range = If(first > 0, " -f " & first, "") & If(last > 0, " -l " & last, "")
        Dim r = ToolRunner.Run(Tool("pdftoppm"), "-r " & dpi & range & " -png " & ToolRunner.Q(pdf) & " " & ToolRunner.Q(Path.Combine(outDir, "page")), Nothing, Log, 1800000)
        If Not r.Ok Then Throw New Exception("pdftoppm failed: " & r.Output)
        ' pdftoppm pads page numbers to the page count width; make the names uniform: page-001.png
        Dim list As New List(Of String)
        For Each f In Directory.GetFiles(outDir, "page-*.png")
            Dim m = Regex.Match(Path.GetFileNameWithoutExtension(f), "page-(\d+)$")
            If Not m.Success Then Continue For
            Dim nice = Path.Combine(outDir, "page-" & Integer.Parse(m.Groups(1).Value).ToString("000") & ".png")
            If Not String.Equals(nice, f, StringComparison.OrdinalIgnoreCase) Then
                If File.Exists(nice) Then File.Delete(nice)
                File.Move(f, nice)
            End If
            list.Add(nice)
        Next
        list.Sort(StringComparer.OrdinalIgnoreCase)
        Return list
    End Function

    ''' <summary>Saves every image embedded in the PDF (card art is often stored this way).</summary>
    Public Function ExtractImages(pdf As String, outDir As String) As List(Of String)
        Directory.CreateDirectory(outDir)
        Dim r = ToolRunner.Run(Tool("pdfimages"), "-png -p " & ToolRunner.Q(pdf) & " " & ToolRunner.Q(Path.Combine(outDir, "img")), Nothing, Log, 1800000)
        If Not r.Ok Then Throw New Exception("pdfimages failed: " & r.Output)
        Dim files = Directory.GetFiles(outDir, "img-*.png").ToList()
        ' drop tiny images (masks, bullets, lines)
        For Each f In files.ToList()
            If New FileInfo(f).Length < 6000 Then
                Try : File.Delete(f) : files.Remove(f) : Catch : End Try
            End If
        Next
        files.Sort(StringComparer.OrdinalIgnoreCase)
        Return files
    End Function

    ''' <summary>OCR a page image with Tesseract (for scanned rulebooks). Languages e.g. "eng+ell".</summary>
    Public Function Ocr(image As String, langs As String) As String
        If s.TesseractPath = "" OrElse Not File.Exists(s.TesseractPath) Then Throw New Exception("Tesseract is not installed. Install it from github.com/UB-Mannheim/tesseract and set its path in Settings.")
        Dim outBase = Path.Combine(Path.GetTempPath(), "bgs_ocr_" & Guid.NewGuid().ToString("N"))
        Dim r = ToolRunner.Run(s.TesseractPath, ToolRunner.Q(image) & " " & ToolRunner.Q(outBase) & " -l " & langs, Nothing, Log)
        Dim txt = outBase & ".txt"
        If Not File.Exists(txt) Then Throw New Exception("Tesseract failed: " & r.Output)
        Dim t = File.ReadAllText(txt)
        File.Delete(txt)
        Return t
    End Function

    ''' <summary>Cleans pdftotext output for reading and for sending to a language model: trims, joins hyphenated words, collapses blank runs.</summary>
    Public Shared Function CleanText(t As String) As String
        t = t.Replace(vbCrLf, vbLf).Replace(ChrW(12), vbLf & "=== page ===" & vbLf)
        t = Regex.Replace(t, "(\w)-\n\s*(\w)", "$1$2")
        t = Regex.Replace(t, "[ \t]{3,}", "   ")
        t = Regex.Replace(t, "[ \t]+\n", vbLf)
        t = Regex.Replace(t, "\n{3,}", vbLf & vbLf)
        Return t.Trim()
    End Function
End Class
