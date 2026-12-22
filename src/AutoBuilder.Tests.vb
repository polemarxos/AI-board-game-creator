Option Strict On
Option Infer On
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks

' Rule tests written from the rulebook, the AI's test tools while it looks for the cause of a problem, fixing one card at
' a time, and asking the designer when a rule keeps failing. (1.16)
Partial Public Class AutoBuilder

    ''' <summary>A rule that keeps failing in the tests: what to ask the designer.</summary>
    Public Class RuleQuestion
        Public Problem As String = ""
        ''' <summary>What the AI found out (its explanation of the cause).</summary>
        Public Explanation As String = ""
        Public Options As New List(Of String)
        Public Guess As String = ""
    End Class
    ''' <summary>Asks the designer about a rule that keeps failing. Returns the answer, "" = let the AI decide, Nothing = nobody answered.</summary>
    Public AskFix As Func(Of RuleQuestion, Task(Of String))
    Public Const IgnoreAnswer As String = "The check is wrong — ignore this problem"
    Public Const LeaveAnswer As String = "Leave the game as it is (stop fixing this)"

    Private Const TestsHelp As String =
        "Write checks (rule tests) that the computer runs in its test games, to see that the game really follows the rulebook." & vbLf &
        "Reply JSON {""tests"": [{""id"": ""short-id"", ""rule"": ""the rule in a few words"", ""kind"": ""setup|always|never|end|sometimes"", ""players"": ""2-4"", ""when"": """", ""expect"": ""<expression>""}]}" & vbLf &
        "- setup: checked once, right after the game is set up (deck size, cards dealt, start values)." & vbLf &
        "- always: must be true after every move (limits like hand size; values never negative). never: must never be true." & vbLf &
        "- end: checked when the game ends; there `winners` (list of seats) exists." & vbLf &
        "- sometimes: must happen at least once in a game (a special card's effect really happens)." & vbLf &
        "- scenario: ONE card in an exact situation (best for card effects): ""players"": 2, ""turn"": 0 (the seat that plays), ""give"": {""0"": {""hand"": [""baron"", ""priest""]}, ""1"": {""hand"": [""guard""]}} (cards put into zones first), " &
        """play"": ""baron"" (the card id to play), ""target"": 1 (the seat to choose, -1 = none), ""choose"": ""priest"" (the option/value/card type to choose, or empty); expect is checked the moment the card's effect has finished — " &
        "there `seat` = the player who played and `target` = the chosen seat. Write one scenario for each card with a special effect." & vbLf &
        "- players (optional): the player counts the rule is for (""2-4"", ""5-8"", 3). when (optional): check only when this is true." & vbLf &
        "Expressions are written in the rules' own language: count('deck'), count('hand', p), zone('hand', p), players(), active(), playerCount, turnNo, round, " &
        "pv(p, 'name'), gv('name'), sum/any/all/filter/len with p => …, contains(list, x)." & vbLf &
        "Extra, only in tests: logged('words') = how many log lines so far contain the words; plays('cardId') = how often cards with that id were played; " &
        "cardCount = all cards in the game; typeCount.<card id> = copies of that card." & vbLf &
        "Write 6–15 tests that matter most: the number of cards for each player count, the set-up, limits, how a round and the game end, who wins, " &
        "and a 'sometimes' test for each special card (with logged('…') and words from the log texts below). Only test what the rulebook clearly says. " &
        "Use ONLY the names listed below (zones, variables, card ids, piece types). An expression reads the game as it is now — there is no 'setup', 'rules' or 'settings' object." & vbLf &
        "Examples (from other games):" & vbLf &
        "{""id"": ""deck"", ""rule"": ""16 cards with 2-4 players"", ""kind"": ""setup"", ""players"": ""2-4"", ""expect"": ""count('deck') + count('aside') + sum(players(), p => count('hand', p)) == 16""}" & vbLf &
        "{""id"": ""hand"", ""rule"": ""at most 2 cards in a hand"", ""kind"": ""always"", ""expect"": ""all(players(), p => count('hand', p) <= 2)""}" & vbLf &
        "{""id"": ""pieces"", ""rule"": ""21 discs for each player"", ""kind"": ""setup"", ""expect"": ""all(players(), p => len(piecesOf(p, 'disc')) == 21)""}" & vbLf &
        "{""id"": ""board"", ""rule"": ""a 7 by 6 grid"", ""kind"": ""setup"", ""expect"": ""len(spaces()) == 42""}" & vbLf &
        "{""id"": ""princess"", ""rule"": ""discarding the Princess knocks you out"", ""kind"": ""sometimes"", ""expect"": ""logged('Princess') > 0""}" & vbLf &
        "{""id"": ""baron"", ""rule"": ""Baron: the player with the lower card is out"", ""kind"": ""scenario"", ""players"": 2, ""turn"": 0, ""give"": {""0"": {""hand"": [""baron"", ""priest""]}, ""1"": {""hand"": [""guard""]}}, ""play"": ""baron"", ""target"": 1, ""choose"": """", ""expect"": ""target.out""}" & vbLf &
        "{""id"": ""cards5"", ""rule"": ""32 cards with 5-8 players"", ""kind"": ""setup"", ""players"": ""5-8"", ""expect"": ""cardCount == 32""}" & vbLf &
        "{""id"": ""winner"", ""rule"": ""one player wins, or nobody when the board is full"", ""kind"": ""end"", ""expect"": ""len(winners) <= 1""}"

    Private Const TestsSchema As String = "{""type"":""object"",""properties"":{""tests"":{""type"":""array"",""maxItems"":20,""items"":{""type"":""object"",""properties"":{" &
        """id"":{""type"":""string""},""rule"":{""type"":""string""},""kind"":{""type"":""string"",""enum"":[""setup"",""always"",""never"",""end"",""sometimes"",""scenario""]}," &
        """players"":{""type"":""string""},""when"":{""type"":""string""},""expect"":{""type"":""string""},""ruleId"":{""type"":""string"",""maxLength"":8},""turn"":{""type"":""integer""},""give"":{""type"":""object""},""play"":{""type"":""string""},""target"":{""type"":""integer""},""choose"":{""type"":""string""}},""required"":[""id"",""rule"",""kind"",""expect""]}}},""required"":[""tests""]}"

    Private Function TestsFile() As String
        Return WorkFile("rule-tests.json")
    End Function

    ''' <summary>The rule tests of this game (empty when none were written).</summary>
    Friend Function LoadRuleTests() As List(Of Object)
        Try
            If File.Exists(TestsFile()) Then Return If(Json.Arr(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(TestsFile()))), "tests")), New List(Of Object))
        Catch
        End Try
        Return New List(Of Object)
    End Function

    Private Sub SaveRuleTests(L As List(Of Object))
        File.WriteAllText(TestsFile(), Json.Stringify(Json.NewObj("tests", L)))
    End Sub

    ''' <summary>The names the rules use (zones, variables, cards, pieces) and the texts they write in the log — for tests and the AI's tools.</summary>
    Private Shared Function GameNames(text As String) As String
        Dim g = Json.Obj(Json.Parse(text))
        If g Is Nothing Then Return ""
        Dim sb As New StringBuilder()
        Dim zl = If(Json.Arr(Json.GetV(g, "zones")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Where(Function(z) z IsNot Nothing).
            Select(Function(z) Json.Str(z, "id") & If(Json.Str(z, "scope") = "player", " (one per player: count('" & Json.Str(z, "id") & "', p))", "")).ToList()
        sb.AppendLine("Zones: " & String.Join(", ", zl))
        Dim vars = Json.Obj(Json.GetV(g, "vars")), pvars = Json.Obj(Json.GetV(g, "playerVars"))
        If vars IsNot Nothing AndAlso vars.Count > 0 Then sb.AppendLine("Game variables: " & String.Join(", ", vars.Keys))
        If pvars IsNot Nothing AndAlso pvars.Count > 0 Then sb.AppendLine("Player variables (pv(p, 'name') or p.name): " & String.Join(", ", pvars.Keys))
        Dim cards = If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Where(Function(c) c IsNot Nothing).ToList()
        If cards.Count > 0 Then sb.AppendLine("Card ids: " & String.Join(", ", cards.Take(70).Select(Function(c) Json.Str(c, "id") & " = " & RulesText0(Json.GetV(c, "name")))))
        Dim pieces = If(Json.Arr(Json.GetV(g, "pieces")), New List(Of Object)).Select(Function(o) Json.Str(Json.Obj(o), "id")).Where(Function(x) x <> "").ToList()
        If pieces.Count > 0 Then sb.AppendLine("Piece types: " & String.Join(", ", pieces))
        ' the log texts: words a 'sometimes' test can look for with logged('…')
        Dim texts As New List(Of String)
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(v As Object)
                   If texts.Count >= 45 Then Return
                   Dim d = Json.Obj(v)
                   If d IsNot Nothing Then
                       If Json.Str(d, "op") = "log" Then
                           Dim t = RulesText0(Json.GetV(d, "text"))
                           If t <> "" AndAlso Not texts.Contains(t) Then texts.Add(t)
                       End If
                       For Each kv In d : walk(kv.Value) : Next
                       Return
                   End If
                   Dim l = Json.Arr(v)
                   If l IsNot Nothing Then
                       For Each x In l : walk(x) : Next
                   End If
               End Sub
        walk(g)
        If texts.Count > 0 Then sb.AppendLine("Texts the rules write in the log ({…} are filled in): " & String.Join(" | ", texts))
        Return sb.ToString()
    End Function

    ''' <summary>The English text of a text value ("x" or {"en": "x", "el": …}).</summary>
    Friend Shared Function RulesText0(v As Object) As String
        If TypeOf v Is String Then Return CStr(v)
        Dim d = Json.Obj(v)
        Return If(d Is Nothing, "", Json.Str(d, "en"))
    End Function

    ''' <summary>The AI writes checks from the rulebook that every test game must pass (rule-tests.json in the work folder).</summary>
    Private Async Function WriteRuleTests(text As String, rules As String) As Task
        ' the card numbers of the game sheet are tests without the AI
        Dim fromSheet = SheetTests(text)
        If fromSheet.Count > 0 Then Say("Rule tests from the game sheet: " & fromSheet.Count & " (the copies of every card).")
        If rules.Trim() = "" Then SaveRuleTests(fromSheet) : Return
        StepTo(0.96, "the AI writes rule tests")
        Say("Writing rule tests from the rulebook (checks every test game must pass)…")
        Dim src = If(File.Exists(Path.Combine(P.Folder, "design.json")), "design", If(File.Exists(Path.Combine(P.Folder, "blueprint.json")), "blueprint", "rules"))
        Dim summary = DescribeBuilt(text, src)
        If summary.Length > 12000 Then summary = summary.Substring(0, 12000) & " …"
        Dim q = TestsHelp & vbLf & vbLf & "=== NAMES IN THE RULES ===" & vbLf & GameNames(text) & vbLf & "=== THE GAME AS MADE ===" & vbLf & summary &
                vbLf & vbLf & "=== RULEBOOK ===" & vbLf & rules
        Dim ans As Dictionary(Of String, Object) = Nothing
        Dim useLedger = LoadLedger().Count > 0
        Try
            If useLedger Then
                ' with the numbered rules: one or more tests per rule, by the checker that does not see how the game was made
                Say("  tests for every numbered rule, written by " & If(CheckEngine IsNot Nothing, "the independent checker AI", "the AI as a checker that does not see the game") & "…")
                checkPhase = True
                Try
                    ans = Json.NewObj("tests", (Await LedgerTests(text)).Cast(Of Object).ToList())
                Finally
                    checkPhase = False
                End Try
            Else
                ans = Await AskJson("You write automatic checks for board game rules. Answer only with JSON.", q, TestsSchema)
            End If
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  (no rule tests from the AI: " & ex.Message & ")")
            SaveRuleTests(fromSheet)
            Return
        End Try
        Dim L As New List(Of Object)(fromSheet)
        Dim seenSigs As New HashSet(Of String)
        Dim ids As New HashSet(Of String)(fromSheet.Select(Function(o) Json.Str(Json.Obj(o), "id")))
        For Each o In If(Json.Arr(Json.GetV(ans, "tests")), New List(Of Object))
            Dim t = Json.Obj(o)
            If t Is Nothing OrElse Json.Str(t, "expect").Trim() = "" OrElse Json.Str(t, "rule").Trim() = "" Then Continue For
            Dim kind = Json.Str(t, "kind", "always").Trim()
            If Not {"setup", "always", "never", "end", "sometimes", "scenario"}.Contains(kind) Then kind = "always"
            Dim id = Regex.Replace(Json.Str(t, "id").ToLowerInvariant(), "[^a-z0-9_-]+", "-").Trim("-"c)
            If id = "" Then id = "t" & (L.Count + 1)
            While ids.Contains(id) : id &= "x" : End While
            ids.Add(id)
            ' the same check twice (a small model repeats itself) is kept once
            Dim sig = kind & "|" & Json.Str(t, "players").Trim() & "|" & Json.Str(t, "when").Trim() & "|" & Json.Str(t, "expect").Trim() & "|" & Json.Str(t, "play").Trim() & "|" & Json.Stringify(Json.GetV(t, "give"), False)
            If Not seenSigs.Add(sig) Then Continue For
            Dim n = Json.NewObj("id", id, "rule", Json.Str(t, "rule").Trim(), "kind", kind, "expect", Json.Str(t, "expect").Trim())
            If Json.Str(t, "ruleId") <> "" Then n("ruleId") = Json.Str(t, "ruleId")
            If Json.Str(t, "when").Trim() <> "" Then n("when") = Json.Str(t, "when").Trim()
            If kind = "scenario" Then
                ' a scenario needs a card to play (or a situation to check) and keeps only the fields that mean something
                If Json.Str(t, "play").Trim() <> "" Then n("play") = Json.Str(t, "play").Trim()
                Dim gv = Json.Obj(Json.GetV(t, "give"))
                If gv IsNot Nothing AndAlso gv.Count > 0 Then n("give") = gv
                n("turn") = Math.Max(0, Json.Num(t, "turn", 0))
                If Json.Num(t, "target", -1) >= 0 Then n("target") = Json.Num(t, "target")
                If Json.Str(t, "choose").Trim() <> "" Then n("choose") = Json.Str(t, "choose").Trim()
                If Not n.ContainsKey("play") AndAlso Not n.ContainsKey("give") Then Continue For
            End If
            Dim pl = Convert.ToString(Json.GetV(t, "players"), Globalization.CultureInfo.InvariantCulture)
            If pl IsNot Nothing AndAlso pl.Trim() <> "" AndAlso pl.Trim().ToLowerInvariant() <> "all" Then n("players") = pl.Trim()
            L.Add(n)
            If L.Count >= If(useLedger, 70, 20) + fromSheet.Count Then Exit For
        Next
        ' a test that names something the rules do not have would only send the fix rounds after a problem that is not there
        Dim g = Json.Obj(Json.Parse(text))
        Dim dropped As New List(Of String)
        L = L.Where(Function(o)
                        Dim why = TestProblem(Json.Obj(o), g)
                        If why <> "" Then dropped.Add(Json.Str(Json.Obj(o), "rule") & " (" & why & ")")
                        Return why = ""
                    End Function).ToList()
        If dropped.Count > 0 Then Say("  " & dropped.Count & " rule test(s) left out, they name things the rules do not have: " & String.Join("; ", dropped.Take(4)) & If(dropped.Count > 4, " …", ""))
        SaveRuleTests(L)
        If L.Count = 0 Then Say("  no usable rule tests (a bigger model, or the online AI for the rules, writes better ones) — the test games still run.") : Return
        Say("  " & L.Count & " rule test(s): " & String.Join(" · ", L.Take(10).Select(Function(x) Json.Str(Json.Obj(x), "rule"))) & If(L.Count > 10, " …", ""))
    End Function

    ''' <summary>Why a rule test cannot work with these rules ("" = it can): an unknown name or function, or an id in quotes
    ''' (zone, card, piece, variable) that the rules do not have.</summary>
    Friend Shared Function TestProblem(t As Dictionary(Of String, Object), g As Dictionary(Of String, Object)) As String
        If t Is Nothing OrElse g Is Nothing Then Return "empty"
        Dim known = RulesValidator.GlobalNamesOf(g)
        For Each k In {"ended", "winners", "cardCount", "typeCount", "seat", "target"} : known.Add(k) : Next
        Dim ids As New HashSet(Of String)(StringComparer.Ordinal)
        For Each k In {"zones", "cards", "pieces"}
            For Each o In If(Json.Arr(Json.GetV(g, k)), New List(Of Object))
                Dim id = Json.Str(Json.Obj(o), "id")
                If id <> "" Then ids.Add(id)
            Next
        Next
        For Each k In {"vars", "playerVars"}
            For Each n In If(Json.Obj(Json.GetV(g, k)), New Dictionary(Of String, Object)).Keys : ids.Add(n) : Next
        Next
        If Json.Str(t, "kind") = "scenario" Then
            Dim pc = Json.Str(t, "play")
            If pc <> "" AndAlso Not ids.Contains(pc) Then Return "no card '" & pc & "' in the rules"
            Dim gv = Json.Obj(Json.GetV(t, "give"))
            If gv IsNot Nothing Then
                For Each seatKv In gv
                    For Each zKv In If(Json.Obj(seatKv.Value), New Dictionary(Of String, Object))
                        If Not ids.Contains(zKv.Key) Then Return "no zone '" & zKv.Key & "' in the rules"
                        For Each c In If(Json.Arr(zKv.Value), New List(Of Object) From {zKv.Value})
                            If Not ids.Contains(Convert.ToString(c)) Then Return "no card '" & Convert.ToString(c) & "' in the rules"
                        Next
                    Next
                Next
            End If
        End If
        For Each field In {"expect", "when"}
            Dim x = Json.Str(t, field)
            If x.Trim() = "" Then Continue For
            For Each n In RulesValidator.BareNames(x)
                If Not known.Contains(n) Then Return "unknown name '" & n & "'"
            Next
            For Each m As Match In Regex.Matches(Regex.Replace(x, "'[^']*'", "''"), "(?<![\w$.])([A-Za-z_]\w*)\s*\(")
                Dim f = m.Groups(1).Value
                If Not RulesValidator.KnownFunctions.Contains(f) Then Return "unknown function '" & f & "'"
            Next
            For Each m As Match In Regex.Matches(x, "\b(zone|cards|count|piecesOf|pieces|plays|ofType|pv|gv)\s*\(([^()']*)'([^']*)'")
                Dim lit = m.Groups(3).Value
                If lit <> "" AndAlso Not ids.Contains(lit) Then Return "no '" & lit & "' in the rules"
            Next
        Next
        Return ""
    End Function

    ''' <summary>Rule tests that do not work themselves (unknown names, errors) are taken out; returns the remaining list.</summary>
    Private Function DropBrokenTests(report As String, tests As List(Of Object)) As List(Of Object)
        Dim broken = HeadlessTest.TestResults(report).Where(Function(t) t.Broken <> "").ToList()
        If broken.Count = 0 Then Return tests
        Dim gone = New HashSet(Of String)(broken.Select(Function(t) t.Id))
        For Each b In broken
            Say("  rule test taken out (the check itself does not work): " & b.Rule & " — " & b.Broken)
        Next
        Dim L = tests.Where(Function(o) Not gone.Contains(Json.Str(Json.Obj(o), "id"))).ToList()
        SaveRuleTests(L)
        Return L
    End Function

    ' ============================== the AI's test tools ==============================
    Public Class Finding
        Public Cause As String = ""
        Public Fix As String = ""
        Public WrongTest As String = ""
        ''' <summary>The steps and the answer, for the fix prompt.</summary>
        Public Text As String = ""
    End Class

    Private Const ToolsHelp As String =
        "You find out WHY the rules of a board game (made into a phone app) go wrong in the computer's test games. You can use tools, one per reply. Reply JSON:" & vbLf &
        "{""tool"": ""<name>"", ""args"": {…}, ""why"": ""what you want to find out (short)"", ""cause"": """", ""fix"": """", ""wrongTest"": """"}" & vbLf &
        "When you know the cause, reply with ""tool"": ""answer"" and fill in cause (one or two sentences), fix (exactly what to change: which card or part of the rules, and what it must do) " &
        "and wrongTest (the id of a rule test that is itself wrong, or empty)." & vbLf &
        "Tools:" & vbLf &
        "- games {""players"": N, ""games"": 1-20}: plays test games with N players: how many ended, the problems, the last log lines of a failed game." & vbLf &
        "- log {""text"": ""words"", ""players"": N}: the log lines of recent test games that contain the words — what really happened." & vbLf &
        "- state {""players"": N, ""game"": 1, ""turn"": T, ""exprs"": [""count('deck')""]}: one test game at turn T: every zone with its cards, the variables, the open choice, the last log lines and the values of your expressions." & vbLf &
        "- rules {""part"": ""turn|setup|round|end|zones|vars|playerVars|procs|<card id or name>""}: that part of the current rules." & vbLf &
        "- test {""expect"": ""<expression>"", ""kind"": ""setup|always|never|end|sometimes"", ""when"": """", ""players"": N}: checks an idea in 8 games (e.g. count('deck') == 32 with 5 players)." & vbLf &
        "Look at the evidence before you answer. A rule test can be wrong itself (it may test something the rulebook does not say): then name it in wrongTest."

    ' short fields: a small model otherwise writes on and on (and every word costs time)
    Private Const ToolSchema As String = "{""type"":""object"",""properties"":{""tool"":{""type"":""string"",""enum"":[""games"",""log"",""state"",""rules"",""test"",""answer""]}," &
        """args"":{""type"":""object""},""why"":{""type"":""string"",""maxLength"":160},""cause"":{""type"":""string"",""maxLength"":400}," &
        """fix"":{""type"":""string"",""maxLength"":600},""wrongTest"":{""type"":""string"",""maxLength"":40}}}"

    ''' <summary>Up to a few rounds of "use a tool, read the result"; the AI ends with the cause and the fix. Never throws (returns what it found).</summary>
    Private Async Function Investigate(problem As String, details As String, server As PlaytestServer, tests As List(Of Object), rules As String) As Task(Of Finding)
        Dim res As New Finding
        Dim text = File.ReadAllText(P.GameFile)
        Dim src = If(File.Exists(Path.Combine(P.Folder, "design.json")), "design", If(File.Exists(Path.Combine(P.Folder, "blueprint.json")), "blueprint", "rules"))
        Dim summary = If(src = "rules", "The rules are in the JSON rules format; look at their parts with the 'rules' tool.", DescribeBuilt(text, src))
        If summary.Length > 9000 Then summary = summary.Substring(0, 9000) & " …"
        Dim maxSteps = If(RulesEngine IsNot Nothing OrElse S.AiMode = "online", 6, 4) ' a stronger online AI gets more steps
        Dim steps As New StringBuilder()
        lastLogs = Nothing
        Say("🔎 The AI looks into the problem with the test tools…")
        For stepNo = 1 To maxSteps + 1
            ct.ThrowIfCancellationRequested()
            Dim last = stepNo > maxSteps
            Dim q As New StringBuilder()
            q.AppendLine(ToolsHelp)
            q.AppendLine().AppendLine("=== THE PROBLEM ===").AppendLine(problem.Trim())
            If details.Trim() <> "" Then q.AppendLine().AppendLine("=== WHAT THE TEST SAW ===").AppendLine(details.Trim())
            If tests.Count > 0 Then q.AppendLine().AppendLine("=== RULE TESTS (written from the rulebook) ===").AppendLine(String.Join(vbLf, tests.Select(Function(o) Json.Str(Json.Obj(o), "id") & ": " & Json.Str(Json.Obj(o), "rule") & " [" & Json.Str(Json.Obj(o), "kind") & ": " & Json.Str(Json.Obj(o), "expect") & "]")))
            q.AppendLine().AppendLine("=== NAMES IN THE RULES ===").AppendLine(GameNames(text))
            q.AppendLine("=== THE GAME AS MADE ===").AppendLine(summary)
            If steps.Length > 0 Then q.AppendLine().AppendLine("=== WHAT YOU FOUND SO FAR ===").AppendLine(steps.ToString())
            q.AppendLine().AppendLine(If(last, "No more tools: give your answer now (""tool"": ""answer"").", "Step " & stepNo & " of " & maxSteps & ": one tool, or your answer."))
            If rules <> "" Then q.AppendLine().AppendLine("=== RULEBOOK ===").AppendLine(rules)
            Dim ans As Dictionary(Of String, Object) = Nothing
            Try
                ans = Await AskJson("You test and debug board game rules. Answer only with JSON.", q.ToString(), ToolSchema)
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                Say("  (the AI could not look further: " & ex.Message & ")")
                Exit For
            End Try
            Dim a = Json.Obj(Json.GetV(ans, "answer"))
            Dim toolName = Json.Str(ans, "tool").Trim().ToLowerInvariant()
            If a Is Nothing AndAlso (toolName = "answer" OrElse (toolName = "" AndAlso Json.Str(ans, "cause").Trim() <> "")) Then a = ans
            If a IsNot Nothing Then
                res.Cause = Json.Str(a, "cause").Trim() : res.Fix = Json.Str(a, "fix").Trim() : res.WrongTest = Json.Str(a, "wrongTest").Trim()
                Exit For
            End If
            If last Then Exit For
            Dim tool = Json.Str(ans, "tool").Trim().ToLowerInvariant()
            Dim args = If(Json.Obj(Json.GetV(ans, "args")), New Dictionary(Of String, Object))
            Dim result As String
            Try
                result = Await RunTool(tool, args, server, tests)
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                result = "The tool failed: " & ex.Message
            End Try
            If result.Length > 3500 Then result = result.Substring(0, 3500) & " …(cut)"
            Dim why = Json.Str(ans, "why").Trim()
            Say("  🔎 " & If(tool = "", "?", tool) & " " & Json.Stringify(args, False).Replace("""tool"":""" & tool & """,", "") & If(why <> "", " — " & why, ""))
            steps.AppendLine("> " & tool & " " & Json.Stringify(args, False)).AppendLine(result).AppendLine()
        Next
        If res.Cause <> "" OrElse res.Fix <> "" Then
            Say("  cause: " & res.Cause & If(res.Fix <> "", vbLf & "  fix: " & res.Fix, ""))
            res.Text = "What the AI found out with the test tools:" & vbLf & "Cause: " & res.Cause & vbLf & "Fix: " & res.Fix
        ElseIf steps.Length > 0 Then
            res.Text = "What the test tools showed:" & vbLf & steps.ToString()
            If res.Text.Length > 4000 Then res.Text = res.Text.Substring(0, 4000) & " …"
        End If
        Return res
    End Function

    Private lastLogs As List(Of Object)

    Private Function PlayersArg(args As Dictionary(Of String, Object)) As Integer
        Dim g = Json.Obj(Json.Parse(File.ReadAllText(P.GameFile)))
        Dim pl = Json.Obj(Json.GetV(g, "players"))
        Dim lo = CInt(Json.Num(pl, "min", 2)), hi = CInt(Json.Num(pl, "max", lo))
        Dim n = CInt(Json.Num(args, "players", lo))
        Return Math.Max(lo, Math.Min(hi, n))
    End Function

    Private Async Function RunJob(server As PlaytestServer, games As Integer, job As Dictionary(Of String, Object)) As Task(Of String)
        Dim js = Json.Stringify(job, False)
        Return Await Task.Run(Function() HeadlessTest.Run(server, games, "easy", 150, Log, "", js, ct), ct)
    End Function

    ''' <summary>Runs one of the AI's test tools and returns what it shows, in words.</summary>
    Private Async Function RunTool(tool As String, args As Dictionary(Of String, Object), server As PlaytestServer, tests As List(Of Object)) As Task(Of String)
        Select Case tool
            Case "games"
                Dim np = PlayersArg(args)
                Dim n = Math.Max(1, Math.Min(20, CInt(Json.Num(args, "games", 6))))
                Dim rep = Await RunJob(server, n, Json.NewObj("counts", New List(Of Object) From {CDbl(np)}, "tests", tests, "cov", True, "keepLog", True))
                If rep Is Nothing Then Return "The games did not finish in time (a game probably never ends)."
                Dim r = Json.Obj(Json.Parse(rep))
                lastLogs = Json.Arr(Json.GetV(r, "logs"))
                Dim per = Json.Obj(Json.GetV(Json.Obj(Json.GetV(r, "perCount")), np.ToString()))
                Dim sb As New StringBuilder()
                If per IsNot Nothing Then sb.AppendLine(np & " players: " & Json.Num(per, "finished") & " of " & Json.Num(per, "games") & " games ended, average " & Json.Num(per, "avgTurns") & " turns.")
                Dim pr = HeadlessTest.Problems(rep)
                sb.AppendLine(If(pr = "", "No problems.", "Problems:" & vbLf & pr))
                Dim de = HeadlessTest.Details(rep)
                If de <> "" Then sb.AppendLine(de)
                Return sb.ToString()
            Case "log"
                Dim np = PlayersArg(args)
                Dim want = Json.Str(args, "text").Trim()
                If lastLogs Is Nothing OrElse Not lastLogs.Any(Function(o) CInt(Json.Num(Json.Obj(o), "players")) = np) Then
                    Dim rep = Await RunJob(server, 3, Json.NewObj("counts", New List(Of Object) From {CDbl(np)}, "keepLog", True))
                    lastLogs = If(rep Is Nothing, Nothing, Json.Arr(Json.GetV(Json.Obj(Json.Parse(rep)), "logs")))
                End If
                If lastLogs Is Nothing OrElse lastLogs.Count = 0 Then Return "No game logs (the games did not run)."
                Dim hits As New List(Of String)
                Dim firstLines As List(Of String) = Nothing
                For Each o In lastLogs
                    Dim lg = Json.Obj(o)
                    If CInt(Json.Num(lg, "players")) <> np Then Continue For
                    Dim lines = If(Json.Arr(Json.GetV(lg, "lines")), New List(Of Object)).Select(Function(x) CStr(x)).ToList()
                    If firstLines Is Nothing Then firstLines = lines
                    For Each l In lines
                        If want = "" OrElse l.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 Then hits.Add("game " & (Json.Num(lg, "game") + 1) & ": " & l)
                        If hits.Count >= 25 Then Exit For
                    Next
                    If hits.Count >= 25 Then Exit For
                Next
                If hits.Count > 0 Then Return String.Join(vbLf, hits)
                Return "No log line contains '" & want & "'. The log of a game with " & np & " players starts:" & vbLf & String.Join(vbLf, If(firstLines, New List(Of String)).Take(14))
            Case "state"
                Dim np = PlayersArg(args)
                Dim exprs = Json.Arr(Json.GetV(args, "exprs"))
                If exprs Is Nothing AndAlso Json.Str(args, "exprs") <> "" Then exprs = New List(Of Object) From {Json.Str(args, "exprs")}
                Dim insp = Json.NewObj("players", CDbl(np), "game", Json.Num(args, "game", 1), "turn", Json.Num(args, "turn", 1), "exprs", If(exprs, New List(Of Object)))
                Dim rep = Await RunJob(server, 1, Json.NewObj("inspect", insp))
                If rep Is Nothing Then Return "The game could not be shown."
                Return Json.Stringify(Json.GetV(Json.Obj(Json.Parse(rep)), "inspect"))
            Case "rules"
                Dim g = Json.Obj(Json.Parse(File.ReadAllText(P.GameFile)))
                Dim part = Json.Str(args, "part").Trim()
                If part <> "" AndAlso g.ContainsKey(part) Then Return Json.Stringify(g(part))
                For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
                    Dim c = Json.Obj(o)
                    If c Is Nothing Then Continue For
                    If String.Equals(Json.Str(c, "id"), part, StringComparison.OrdinalIgnoreCase) OrElse String.Equals(RulesText0(Json.GetV(c, "name")), part, StringComparison.OrdinalIgnoreCase) Then Return Json.Stringify(c)
                Next
                Return "No part '" & part & "'. Parts: " & String.Join(", ", g.Keys) & "; or a card id."
            Case "test"
                Dim np = PlayersArg(args)
                Dim t = Json.NewObj("id", "idea", "rule", "your idea", "kind", Json.Str(args, "kind", "always"), "expect", Json.Str(args, "expect"))
                If Json.Str(args, "when") <> "" Then t("when") = Json.Str(args, "when")
                If Json.Str(args, "expect").Trim() = "" Then Return "Give ""expect"": an expression."
                Dim job = Json.NewObj("tests", New List(Of Object) From {t})
                If args.ContainsKey("players") Then job("counts") = New List(Of Object) From {CDbl(np)}
                Dim rep = Await RunJob(server, 8, job)
                Dim tr = HeadlessTest.TestResults(rep).FirstOrDefault()
                If tr Is Nothing Then Return "The check could not run."
                If tr.Broken <> "" Then Return "The check does not work: " & tr.Broken
                If Json.Str(t, "kind") = "sometimes" Then Return If(tr.Hits > 0, "It happened in " & tr.Hits & " of " & tr.Games & " games.", "It never happened in " & tr.Games & " games.")
                Return If(tr.Fails = 0, "True in all " & tr.Games & " games.", "False in " & tr.Fails & " of " & tr.Games & " games, e.g. " & tr.Example)
            Case Else
                Return "Unknown tool '" & tool & "'. Tools: games, log, state, rules, test — or give your answer."
        End Select
    End Function

    ' ============================== one card at a time ==============================
    ''' <summary>When the problem is inside one special card of a Game Maker design ("@ cards.N…"), only that card's rule is
    ''' written again (with the problem and what the test tools found). Returns True when a new version was made.</summary>
    Private Async Function TryFixOneCard(problem As String, rules As String) As Task(Of Boolean)
        Dim dj = Path.Combine(P.Folder, "design.json")
        If Not File.Exists(dj) Then Return False
        Dim m = Regex.Match(problem, "@ cards\.(\d+)\.")
        If Not m.Success Then Return False
        Dim d = GameDesign.Load(dj)
        Dim idx = Integer.Parse(m.Groups(1).Value)
        If idx < 0 OrElse idx >= d.Cards.Count Then Return False
        Dim c = d.Cards(idx)
        If c.Effect <> "custom" Then Return False
        Say("Writing only the special rule of " & c.NameEn & " again (the problem is there)…")
        Dim old = c.Ops
        Await WriteCustomCards(d, rules, New List(Of DesignCard) From {c}, problem)
        If c.Ops Is Nothing OrElse c.Ops.Count = 0 Then c.Ops = old : Say("  no working new version — the whole design is changed instead.") : Return False
        If old IsNot Nothing AndAlso Json.Stringify(old, False) = Json.Stringify(c.Ops, False) Then Return False
        ApplyDesign(d)
        Return True
    End Function

    ' ============================== problems the designer settled ==============================
    ''' <summary>Problem lines whose cause the designer said to ignore are left out.</summary>
    Private Shared Function DropIgnored(problems As String, ignored As HashSet(Of String)) As String
        If ignored.Count = 0 OrElse problems = "" Then Return problems
        Return String.Join(vbLf, problems.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Where(Function(l) Not ignored.Contains(CauseOf(l))))
    End Function

    ''' <summary>The cause of the first line of a problem text.</summary>
    Private Shared Function MainCause(problem As String) As String
        Dim first = problem.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
        Return If(first Is Nothing, "", CauseOf(first))
    End Function

    ''' <summary>The id of the rule test a problem line is about ("Rule test failed: <rule> — …"), or "".</summary>
    Private Shared Function TestOfProblem(problem As String, tests As List(Of Object)) As String
        Dim m = Regex.Match(problem, "Rule test failed: (.+?) — ")
        If Not m.Success Then Return ""
        Dim t = tests.Select(Function(o) Json.Obj(o)).FirstOrDefault(Function(x) x IsNot Nothing AndAlso Json.Str(x, "rule") = m.Groups(1).Value)
        Return If(t Is Nothing, "", Json.Str(t, "id"))
    End Function
End Class
