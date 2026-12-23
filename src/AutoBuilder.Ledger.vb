Option Strict On
Option Infer On
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks

' The rule list (1.20): the rulebook cut into numbered single rules (R1, R2, …). Every rule is then
'  - given to the AI that writes the rules ("follow every numbered rule"),
'  - checked one by one against the game as built (done / missing / different),
'  - turned into rule tests by a checker that does not see how the game was made (special cases become exact-situation tests),
' and the coverage list shows for every rule: ✔ done and tested, ⚠ not tested, ✖ missing, different or its test failed.
' The designer can mark rules as right or write a correction (the Rules review screen).
Partial Public Class AutoBuilder

    Public Class LedgerRule
        Public Id As String = ""
        Public Text As String = ""
        ''' <summary>players, setup, turn, card, round, end, special or other.</summary>
        Public Kind As String = "other"
        ''' <summary>The card it is about ("" = none).</summary>
        Public Card As String = ""
        ''' <summary>A special case or clarification ("if … then …"): it gets an exact-situation test.</summary>
        Public Special As Boolean
        Public Page As Integer
        ''' <summary>The check against the game as built: "" (not checked), done, missing or different.</summary>
        Public Impl As String = ""
        ''' <summary>What the game does instead (when missing or different).</summary>
        Public Built As String = ""
        ''' <summary>The designer said the game does this rule right.</summary>
        Public Approved As Boolean
        ''' <summary>The designer's correction (what the rule really is), waiting to be applied.</summary>
        Public Correction As String = ""

        Public Function ToJson() As Dictionary(Of String, Object)
            Dim d = Json.NewObj("id", Id, "text", Text, "kind", Kind, "card", Card, "special", Special, "page", CDbl(Page))
            If Impl <> "" Then d("impl") = Impl
            If Built <> "" Then d("built") = Built
            If Approved Then d("approved") = True
            If Correction <> "" Then d("correction") = Correction
            Return d
        End Function

        Public Shared Function FromJson(d As Dictionary(Of String, Object)) As LedgerRule
            Return New LedgerRule With {.Id = Json.Str(d, "id"), .Text = Json.Str(d, "text"), .Kind = Json.Str(d, "kind", "other"), .Card = Json.Str(d, "card"),
                                        .Special = TypeOf Json.GetV(d, "special") Is Boolean AndAlso CBool(Json.GetV(d, "special")), .Page = CInt(Json.Num(d, "page", 0)),
                                        .Impl = Json.Str(d, "impl"), .Built = Json.Str(d, "built"),
                                        .Approved = TypeOf Json.GetV(d, "approved") Is Boolean AndAlso CBool(Json.GetV(d, "approved")), .Correction = Json.Str(d, "correction")}
        End Function

        Public Function Line() As String
            Return Id & If(Kind <> "other", " (" & Kind & If(Card <> "", ": " & Card, "") & ")", "") & ": " & Text
        End Function
    End Class

    ''' <summary>One rule with how it stands now (for the coverage list and the review screen).</summary>
    Public Class RuleCoverage
        Public Rule As LedgerRule
        ''' <summary>ok (done, tested, passed), untested, failed (a test failed), missing, different.</summary>
        Public Status As String = "untested"
        Public Tests As New List(Of String)
        ''' <summary>What the game does for this rule, in words (from the game as built).</summary>
        Public InGame As String = ""
        Public Detail As String = ""
    End Class

    Private Const LedgerSchema As String = "{""type"":""object"",""properties"":{""rules"":{""type"":""array"",""maxItems"":60,""items"":{""type"":""object"",""properties"":{" &
        """text"":{""type"":""string"",""maxLength"":240},""kind"":{""type"":""string"",""enum"":[""players"",""setup"",""turn"",""card"",""round"",""end"",""special"",""other""]}," &
        """card"":{""type"":""string"",""maxLength"":40},""special"":{""type"":""boolean""}},""required"":[""text"",""kind""]}}},""required"":[""rules""]}"

    Private Const LedgerCheckSchema As String = "{""type"":""object"",""properties"":{""problems"":{""type"":""array"",""maxItems"":10,""items"":{""type"":""object"",""properties"":{" &
        """id"":{""type"":""string"",""maxLength"":8},""status"":{""type"":""string"",""enum"":[""missing"",""different""]},""built"":{""type"":""string"",""maxLength"":200}},""required"":[""id"",""status"",""built""]}}},""required"":[""problems""]}"

    Private Function LedgerFile() As String
        Return WorkFile("rule-ledger.json")
    End Function

    ''' <summary>The numbered rules of this game (empty when there are none yet).</summary>
    Friend Function LoadLedger() As List(Of LedgerRule)
        Try
            If File.Exists(LedgerFile()) Then
                Return If(Json.Arr(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(LedgerFile()))), "rules")), New List(Of Object)).
                    Select(Function(o) LedgerRule.FromJson(Json.Obj(o))).Where(Function(r) r.Id <> "" AndAlso r.Text <> "").ToList()
            End If
        Catch
        End Try
        Return New List(Of LedgerRule)
    End Function

    Friend Sub SaveLedger(L As List(Of LedgerRule), Optional bookHash As String = Nothing)
        Dim old As String = Nothing
        Try
            If bookHash Is Nothing AndAlso File.Exists(LedgerFile()) Then old = Json.Str(Json.Obj(Json.Parse(File.ReadAllText(LedgerFile()))), "book")
        Catch
        End Try
        File.WriteAllText(LedgerFile(), Json.Stringify(Json.NewObj("book", If(bookHash, If(old, "")), "rules", L.Select(Function(r) CObj(r.ToJson())).ToList())))
    End Sub

    Private Shared Function TextHash(s As String) As String
        Using sha = Security.Cryptography.SHA256.Create()
            Return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(If(s, "")))).Replace("-", "").Substring(0, 16)
        End Using
    End Function

    ''' <summary>The rulebook in pieces of about maxChars, cut at page marks (or paragraphs), with the page number each starts on.</summary>
    Friend Shared Function BookPieces(rules As String, maxChars As Integer) As List(Of Tuple(Of Integer, String))
        Dim pages = Regex.Split(If(rules, ""), "\r?\n=== page ===\r?\n")
        Dim L As New List(Of Tuple(Of Integer, String))
        Dim cur As New StringBuilder(), startPage = 1
        For i = 0 To pages.Length - 1
            Dim pg = pages(i).Trim()
            If pg = "" Then Continue For
            ' a very long page is cut at paragraphs
            Dim parts = If(pg.Length > maxChars, Regex.Split(pg, "\r?\n\s*\r?\n").ToList(), New List(Of String) From {pg})
            For Each part In parts
                If cur.Length > 0 AndAlso cur.Length + part.Length > maxChars Then
                    L.Add(Tuple.Create(startPage, cur.ToString())) : cur.Clear() : startPage = i + 1
                End If
                If cur.Length = 0 Then startPage = i + 1
                cur.AppendLine(part).AppendLine()
            Next
        Next
        If cur.Length > 0 Then L.Add(Tuple.Create(startPage, cur.ToString()))
        Return L
    End Function

    ''' <summary>Step 2: the rulebook cut into numbered single rules. Kept while the rulebook does not change (with the designer's marks).</summary>
    Private Async Function MakeLedger() As Task
        Dim rules = Await RulesText()
        If rules.Trim().Length < 200 Then Return
        Dim h = TextHash(If(File.Exists(WorkFile("manual.txt")), File.ReadAllText(WorkFile("manual.txt")), rules))
        Try
            If File.Exists(LedgerFile()) AndAlso Json.Str(Json.Obj(Json.Parse(File.ReadAllText(LedgerFile()))), "book") = h AndAlso LoadLedger().Count > 0 Then
                Say("Rule list: " & LoadLedger().Count & " numbered rules (the rulebook did not change).")
                Return
            End If
        Catch
        End Try
        StepTo(0.9, "the AI makes the numbered rule list")
        Say("Making the numbered rule list (every single rule of the rulebook, so none is forgotten)…")
        Dim L As New List(Of LedgerRule)
        Dim seen As New HashSet(Of String)
        ' the whole rulebook, not its summary (a long rulebook is summarised for the other questions)
        Dim full = If(File.Exists(WorkFile("manual.txt")), File.ReadAllText(WorkFile("manual.txt")), rules)
        Dim pieces = BookPieces(full, 6000)
        Dim k = 0
        For Each pc In pieces
            k += 1
            ct.ThrowIfCancellationRequested()
            StepTo(0.9 + 0.09 * k / Math.Max(1, pieces.Count), "the AI makes the numbered rule list (" & k & "/" & pieces.Count & ")")
            Dim q = "Cut THIS PART of the rulebook into single rules that matter for playing the game, one rule per item, in the rulebook's order." & vbLf &
                    "- One short sentence each, with the exact numbers and words of the rulebook (copies, cards dealt, points, who chooses, ""may"" or ""must"")." & vbLf &
                    "- Every card's effect is its own item (kind card, card = its name). A card that is used only with some numbers of players: say so in its item." & vbLf &
                    "- Every special case or clarification (""if …"", ""unless …"", ""even if …"", ""if the deck is empty …"", ties) is its own item with special: true." & vbLf &
                    "- What changes with the number of players is its own item for each player count (kind players)." & vbLf &
                    "- Leave out the story, the list of components in the box, tips, and how the cards look." & vbLf &
                    "kind: players | setup | turn | card | round | end | special | other." & vbLf &
                    "Reply JSON {""rules"": [{""text"": ""…"", ""kind"": ""card"", ""card"": ""Guard"", ""special"": false}]}. An empty list if this part has no rules." & vbLf & vbLf &
                    "=== THIS PART (page " & pc.Item1 & ") ===" & vbLf & pc.Item2 & vbLf & vbLf & "=== RULEBOOK ===" & vbLf & rules
            Dim ans As Dictionary(Of String, Object)
            Try
                ans = Await AskJson("You cut board game rulebooks into exact single rules. Answer only with JSON.", q, LedgerSchema)
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                Say("  (a part of the rule list could not be made: " & ex.Message & ")") : Continue For
            End Try
            For Each o In If(Json.Arr(Json.GetV(ans, "rules")), New List(Of Object))
                Dim d = Json.Obj(o)
                If d Is Nothing Then Continue For
                Dim t = Regex.Replace(Json.Str(d, "text").Trim(), "\s+", " ")
                ' headings and empty lines are not rules ("Cards (number, name, copies, effect):")
                If t.Length < 8 OrElse t.EndsWith(":") OrElse Regex.Matches(t, "\p{L}+").Count < 4 Then Continue For
                Dim key = Regex.Replace(t.ToLowerInvariant(), "[^\p{L}\p{N}]+", "")
                If Not seen.Add(key) Then Continue For
                Dim kind = Json.Str(d, "kind", "other").Trim().ToLowerInvariant()
                If Not {"players", "setup", "turn", "card", "round", "end", "special", "other"}.Contains(kind) Then kind = "other"
                Dim sp = (TypeOf Json.GetV(d, "special") Is Boolean AndAlso CBool(Json.GetV(d, "special"))) OrElse kind = "special"
                Dim card = Json.Str(d, "card").Trim()
                If {"card", "cards", "none", "-", "n/a", "all", "any"}.Contains(card.ToLowerInvariant()) Then card = ""
                L.Add(New LedgerRule With {.Id = "R" & (L.Count + 1), .Text = t, .Kind = kind, .Card = card, .Special = sp, .Page = pc.Item1})
                If L.Count >= 150 Then Exit For
            Next
            If L.Count >= 150 Then Exit For
        Next
        If L.Count = 0 Then Say("  (no rule list — a bigger model makes it better; the build goes on without it)") : Return
        ' the designer's marks of an older list stay with the same rules
        Dim old = LoadLedger()
        For Each r In L
            Dim o = old.FirstOrDefault(Function(x) x.Text = r.Text)
            If o IsNot Nothing Then r.Approved = o.Approved : r.Correction = o.Correction
        Next
        SaveLedger(L, h)
        Say("  " & L.Count & " numbered rules (" & L.Where(Function(r) r.Special).Count() & " special cases). They are checked one by one later.")
    End Function

    ''' <summary>The numbered rules for the AI's questions ("" when there are none or they are too long).</summary>
    Private Function LedgerForAi(Optional maxChars As Integer = 9000) As String
        Dim L = LoadLedger()
        If L.Count = 0 Then Return ""
        Dim sb As New StringBuilder()
        For Each r In L
            Dim ln = r.Line() & If(r.Correction <> "", " — CORRECTED BY THE DESIGNER: " & r.Correction, "")
            If sb.Length + ln.Length > maxChars Then sb.AppendLine("…") : Exit For
            sb.AppendLine(ln)
        Next
        Return sb.ToString().TrimEnd()
    End Function

    ''' <summary>The rule list checked one by one against the game as built. Rules the game does not do (or does
    ''' differently) come back as lines for the differences list; every rule gets done / missing / different.</summary>
    ''' <summary>The rule numbers named in a text ("R12 Bishop: …"); Nothing when there are none (then all rules are checked).</summary>
    Friend Shared Function RuleIdsIn(text As String) As HashSet(Of String)
        Dim ids As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each m As Match In Regex.Matches(If(text, ""), "(?m)^\s*(?:-\s*)?(R\d+)\b")
            ids.Add(m.Groups(1).Value.ToUpperInvariant())
        Next
        Return If(ids.Count = 0, Nothing, ids)
    End Function

    Private Async Function CheckLedger(built As String, Optional onlyRules As HashSet(Of String) = Nothing) As Task(Of List(Of String))
        Dim lines As New List(Of String)
        Dim L = LoadLedger()
        If L.Count = 0 Then Return lines
        ' after a fix only the rules that were different are checked again; rules the designer marked right are not checked
        Dim checkable = L.Where(Function(r) r.Kind <> "other" AndAlso Not r.Approved AndAlso (onlyRules Is Nothing OrElse onlyRules.Contains(r.Id))).ToList()
        If checkable.Count = 0 Then Return lines
        Say("Checking the " & checkable.Count & " numbered rules one by one…")
        Dim batch = 15
        For i = 0 To checkable.Count - 1 Step batch
            ct.ThrowIfCancellationRequested()
            Dim part = checkable.Skip(i).Take(batch).ToList()
            StepTo(0.67 + 0.05 * i / Math.Max(1, checkable.Count), "checking the numbered rules (" & Math.Min(checkable.Count, i + batch) & "/" & checkable.Count & ")")
            Dim q = "Below are numbered rules from the rulebook and a description of THE GAME AS BUILT. For each numbered rule, decide if the game does it." & vbLf &
                    "List ONLY the rules where a player would really PLAY differently in the app: the game does not do it (missing) or does it differently (different), with what the game does instead (built, one short sentence)." & vbLf &
                    "NOT a difference: the same rule in other or shorter words; a detail the description does not mention; and what the app always does by itself — shuffling, dealing, " &
                    "discarding a knocked-out player's hand face up, revealing hands at the end, not letting players who are out or protected be chosen, a card with no one to choose " &
                    "being discarded without effect, drawing the removed card when the deck is empty, winning at once when a player has enough tokens, hidden hands, who starts." & vbLf &
                    "Reply JSON {""problems"": [{""id"": ""R7"", ""status"": ""missing"", ""built"": ""…""}]} — an empty list when the game does all of them." & vbLf & vbLf &
                    "=== NUMBERED RULES ===" & vbLf & String.Join(vbLf, part.Select(Function(r) r.Line())) & vbLf & vbLf &
                    "=== THE GAME AS BUILT ===" & vbLf & built
            Dim ans As Dictionary(Of String, Object)
            Try
                ans = Await AskJson("You check board game apps rule by rule. Answer only with JSON.", q, LedgerCheckSchema)
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                Say("  (a part of the rule-by-rule check could not run: " & ex.Message & ")") : Continue For
            End Try
            Dim bad As New Dictionary(Of String, Dictionary(Of String, Object))(StringComparer.OrdinalIgnoreCase)
            For Each o In If(Json.Arr(Json.GetV(ans, "problems")), New List(Of Object))
                Dim d = Json.Obj(o)
                If d Is Nothing Then Continue For
                Dim id = Json.Str(d, "id").Trim().ToUpperInvariant()
                If Not id.StartsWith("R") Then id = "R" & id
                If part.Any(Function(r) r.Id = id) AndAlso Json.Str(d, "built").Trim() <> "" Then bad(id) = d
            Next
            For Each r In part
                If bad.ContainsKey(r.Id) Then
                    r.Impl = If(Json.Str(bad(r.Id), "status") = "missing", "missing", "different")
                    r.Built = Json.Str(bad(r.Id), "built").Trim()
                    ' a rule the designer marked as right is not reported again
                    If Not r.Approved Then lines.Add(r.Id & " " & If(r.Card <> "", r.Card, r.Kind) & ": the rulebook says " & r.Text.TrimEnd("."c) & "; the game: " & If(r.Impl = "missing", "does not do this (" & r.Built.TrimEnd("."c) & ")", r.Built.TrimEnd("."c)) & ".")
                Else
                    r.Impl = "done" : r.Built = ""
                End If
            Next
        Next
        ' the rules not checked (kind other) keep no status
        Dim all = LoadLedger()
        For Each r In all
            Dim c = checkable.FirstOrDefault(Function(x) x.Id = r.Id)
            If c IsNot Nothing Then r.Impl = c.Impl : r.Built = c.Built
        Next
        SaveLedger(all)
        ' the most important first, at most 15 for one fix (each one makes the fix longer); the rest are found by the next check
        Dim prio = Function(ln As String) As Integer
                       Dim r = all.FirstOrDefault(Function(x) ln.StartsWith(x.Id & " "))
                       If r Is Nothing Then Return 9
                       Return If(r.Kind = "players" OrElse r.Kind = "setup", 0, If(r.Kind = "card", 1, If(r.Special, 3, 2)))
                   End Function
        lines = lines.OrderBy(prio).Take(15).ToList()
        Dim miss = all.Where(Function(r) r.Impl = "missing").Count(), diff = all.Where(Function(r) r.Impl = "different").Count()
        Say(If(miss + diff = 0, "  ✔ every numbered rule is in the game.", "  " & miss & " rule(s) missing, " & diff & " done differently."))
        Return lines
    End Function

    ''' <summary>Rule tests written from the rule list by the checker AI, which sees the rulebook and the names the rules use,
    ''' but not how the game was made (so it does not test the game's own mistakes as right). Special cases become
    ''' exact-situation tests. Every test keeps the number of its rule.</summary>
    Private Async Function LedgerTests(text As String) As Task(Of List(Of Dictionary(Of String, Object)))
        Dim result As New List(Of Dictionary(Of String, Object))
        Dim L = LoadLedger().Where(Function(r) {"players", "setup", "turn", "card", "round", "end", "special"}.Contains(r.Kind)).ToList()
        If L.Count = 0 Then Return result
        ' the most useful first: special cases and cards, then the rest; at most 48 rules (time)
        L = L.OrderBy(Function(r) If(r.Special, 0, If(r.Kind = "card", 1, 2))).Take(48).OrderBy(Function(r) CInt(r.Id.Substring(1))).ToList()
        Dim names = GameNames(text)
        Dim batch = 8
        For i = 0 To L.Count - 1 Step batch
            ct.ThrowIfCancellationRequested()
            Dim part = L.Skip(i).Take(batch).ToList()
            StepTo(0.96 + 0.03 * i / Math.Max(1, L.Count), "the checker writes rule tests (" & Math.Min(L.Count, i + batch) & "/" & L.Count & ")")
            Dim q = TestsHelp & vbLf &
                    "Write one test for EACH numbered rule below that can be checked (skip a rule only when no expression can check it). Put the rule's number in ""ruleId"" (e.g. ""R7"")." & vbLf &
                    "A special case (special: true) or a card's effect: write a scenario (an exact situation: give, play, target, choose, expect) whenever possible." & vbLf &
                    "Use only the names below. You do not see how the game was made: test what the RULEBOOK says, not what you guess the game does." & vbLf & vbLf &
                    "=== NAMES IN THE RULES ===" & vbLf & names & vbLf & vbLf &
                    "=== NUMBERED RULES TO TEST ===" & vbLf & String.Join(vbLf, part.Select(Function(r) r.Line() & If(r.Special, " [special: true]", "") & If(r.Correction <> "", " — CORRECTED: " & r.Correction, ""))) & vbLf & vbLf &
                    "=== RULEBOOK ===" & vbLf & book
            Dim ans As Dictionary(Of String, Object)
            Try
                ans = Await AskJson("You write automatic checks for board game rules. Answer only with JSON.", q, TestsSchema)
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                Say("  (some rule tests could not be written: " & ex.Message & ")") : Continue For
            End Try
            For Each o In If(Json.Arr(Json.GetV(ans, "tests")), New List(Of Object))
                Dim t = Json.Obj(o)
                If t Is Nothing Then Continue For
                Dim rid = Json.Str(t, "ruleId").Trim().ToUpperInvariant()
                If rid <> "" AndAlso Not rid.StartsWith("R") Then rid = "R" & rid
                If Not part.Any(Function(r) r.Id = rid) Then rid = ""
                If rid <> "" Then t("ruleId") = rid Else t.Remove("ruleId")
                result.Add(t)
            Next
        Next
        Return result
    End Function

    ''' <summary>Writes the rule tests of the game as it is now (command line check of the test writing).</summary>
    Friend Async Function WriteTestsOnlyAsync(token As Threading.CancellationToken) As Task
        ct = token
        Dim rules = Await RulesText()
        rulesPhase = True
        Await WriteRuleTests(File.ReadAllText(P.GameFile), rules)
        rulesPhase = False
    End Function

    ''' <summary>Every rule with how it stands: the check against the game, its tests and their last results.</summary>
    Friend Function Coverage() As List(Of RuleCoverage)
        Dim res As New List(Of RuleCoverage)
        Dim L = LoadLedger()
        If L.Count = 0 Then Return res
        Dim tests = LoadRuleTests().Select(Function(o) Json.Obj(o)).Where(Function(t) t IsNot Nothing).ToList()
        Dim results As List(Of HeadlessTest.TestResult) = New List(Of HeadlessTest.TestResult)
        Try
            If File.Exists(WorkFile("last-test.json")) Then results = HeadlessTest.TestResults(File.ReadAllText(WorkFile("last-test.json")))
        Catch
        End Try
        Dim game As Dictionary(Of String, Object) = Nothing
        Try
            If File.Exists(P.GameFile) Then game = Json.Obj(Json.Parse(File.ReadAllText(P.GameFile)))
        Catch
        End Try
        For Each r In L
            Dim c As New RuleCoverage With {.Rule = r}
            Dim mine = tests.Where(Function(t) Json.Str(t, "ruleId") = r.Id).ToList()
            c.Tests = mine.Select(Function(t) Json.Str(t, "id")).ToList()
            c.InGame = InGameText(r, game)
            Dim failed As New List(Of String), passed = 0, broken = 0
            For Each t In mine
                Dim tr = results.FirstOrDefault(Function(x) x.Id = Json.Str(t, "id"))
                If tr Is Nothing Then Continue For
                If tr.Broken <> "" Then
                    broken += 1
                ElseIf tr.Fails > 0 OrElse ((tr.Kind = "sometimes" OrElse tr.Kind = "scenario") AndAlso tr.Hits = 0 AndAlso tr.Games > 0) Then
                    failed.Add(Json.Str(t, "rule") & If(tr.Example <> "", " (" & tr.Example & ")", ""))
                ElseIf tr.Games > 0 Then
                    passed += 1
                End If
            Next
            If r.Impl = "missing" OrElse r.Impl = "different" Then
                c.Status = r.Impl : c.Detail = r.Built
            ElseIf failed.Count > 0 Then
                c.Status = "failed" : c.Detail = String.Join("; ", failed)
            ElseIf passed > 0 Then
                c.Status = "ok"
            Else
                c.Status = "untested"
            End If
            If r.Approved AndAlso c.Status <> "failed" Then c.Status = "ok"
            res.Add(c)
        Next
        Return res
    End Function

    ''' <summary>"42 rules: 35 ✔ · 4 ⚠ not tested · 3 ✖" ("" when there is no rule list).</summary>
    Friend Function CoverageSummary() As String
        Dim c = Coverage()
        If c.Count = 0 Then Return ""
        Dim ok = c.Where(Function(x) x.Status = "ok").Count(), un = c.Where(Function(x) x.Status = "untested").Count()
        Dim bad = c.Count - ok - un
        Return c.Count & " numbered rules: " & ok & " ✔ done and tested · " & un & " ⚠ not tested · " & bad & " ✖ missing, different or failing"
    End Function

    ''' <summary>What the game does for a rule, in words: the card's rule in the game; for players and set-up the
    ''' numbers of the game; else the sentence of the game's own rules text that shares the most words with the rule.</summary>
    Private Shared Function InGameText(r As LedgerRule, game As Dictionary(Of String, Object)) As String
        If game Is Nothing Then Return ""
        Dim norm = Function(x As String) Regex.Replace(If(x, "").ToLowerInvariant(), "[^\p{L}\p{N}]+", "")
        Dim cards = If(Json.Arr(Json.GetV(game, "cards")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Where(Function(c) c IsNot Nothing).ToList()
        If r.Card <> "" Then
            Dim nc = norm(r.Card)
            ' the same name first ("Princess" is not "Prince"), then a longer or shorter name when only one card fits
            Dim hit = cards.FirstOrDefault(Function(c) norm(RulesText0(Json.GetV(c, "name"))) = nc)
            If hit Is Nothing AndAlso nc.Length >= 4 Then
                Dim close = cards.Where(Function(c)
                                            Dim nm = norm(RulesText0(Json.GetV(c, "name")))
                                            Return nm <> "" AndAlso (nm.StartsWith(nc) OrElse nc.StartsWith(nm))
                                        End Function).ToList()
                If close.Count = 1 Then hit = close(0)
            End If
            If hit IsNot Nothing Then
                Dim rule = RulesText0(Json.GetV(hit, "rule"))
                If rule = "" Then rule = RulesText0(Json.GetV(hit, "text"))
                Return RulesText0(Json.GetV(hit, "name")) & " (" & CopiesText(Json.GetV(hit, "count"), game) & "): " & rule
            End If
        End If
        If r.Kind = "players" OrElse r.Kind = "setup" Then
            Dim pl = Json.Obj(Json.GetV(game, "players"))
            Dim mn = CInt(Json.Num(pl, "min", 1)), mx = CInt(Json.Num(pl, "max", mn))
            Dim sizes As New List(Of String)
            Dim startNp = mn, last = -1
            For np = mn To mx + 1
                Dim tot = -1
                If np <= mx Then
                    tot = 0
                    For Each c In cards
                        tot += CopiesAt(Json.GetV(c, "count"), np)
                    Next
                End If
                If np > mn AndAlso tot <> last Then
                    sizes.Add(If(startNp = np - 1, startNp.ToString(), startNp & "–" & (np - 1)) & " players: " & last & " cards")
                    startNp = np
                End If
                last = tot
            Next
            Dim facts = mn & If(mx <> mn, "–" & mx, "") & " players." & If(cards.Count > 0, " " & String.Join("; ", sizes) & ".", "")
            Dim rtS = BestSentence(r, game)
            Return facts & If(rtS <> "", " " & rtS, "")
        End If
        Return BestSentence(r, game)
    End Function

    Private Shared Function CopiesAt(cnt As Object, np As Integer) As Integer
        If TypeOf cnt Is Double Then Return CInt(CDbl(cnt))
        Dim m = Json.Obj(cnt)
        If m Is Nothing Then Return 1
        Dim v = Json.GetV(m, np.ToString())
        Return CInt(If(TypeOf v Is Double, CDbl(v), Json.Num(m, "default", 0)))
    End Function

    Private Shared Function CopiesText(cnt As Object, game As Dictionary(Of String, Object)) As String
        If TypeOf cnt Is Double Then Return CDbl(cnt).ToString() & " in the deck"
        Dim pl = Json.Obj(Json.GetV(game, "players"))
        Dim mn = CInt(Json.Num(pl, "min", 1)), mx = CInt(Json.Num(pl, "max", mn))
        Dim parts As New List(Of String)
        Dim startNp = mn, last = -1
        For np = mn To mx + 1
            Dim v = If(np <= mx, CopiesAt(cnt, np), -1)
            If np > mn AndAlso v <> last Then
                parts.Add(last & " with " & If(startNp = np - 1, startNp.ToString(), startNp & "–" & (np - 1)) & " players")
                startNp = np
            End If
            last = v
        Next
        Return String.Join(", ", parts)
    End Function

    ''' <summary>The sentence of the game's own rules text that shares the most words with the rule ("" when none shares enough).</summary>
    Private Shared Function BestSentence(r As LedgerRule, game As Dictionary(Of String, Object)) As String
        Dim rt = RulesText0(Json.GetV(game, "rulesText"))
        If rt = "" Then Return ""
        Dim words = Regex.Matches(r.Text.ToLowerInvariant(), "\p{L}{4,}").Cast(Of Match)().Select(Function(m) m.Value).Distinct().ToList()
        If words.Count = 0 Then Return ""
        Dim best = "", bestN = 0
        For Each sent In Regex.Split(rt, "(?<=[.!?])\s+|\r?\n")
            Dim low = sent.ToLowerInvariant()
            Dim n = words.Where(Function(w) low.Contains(w)).Count()
            If n > bestN Then bestN = n : best = sent.Trim()
        Next
        Return If(bestN >= Math.Max(2, CInt(Math.Ceiling(words.Count * 0.4))), best, "")
    End Function
End Class
