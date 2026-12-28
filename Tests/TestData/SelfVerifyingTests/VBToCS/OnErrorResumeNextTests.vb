Imports System
Imports System.Collections.Generic
Imports Xunit

''' <summary>
''' Methods that ignore errors with On Error Resume Next: each statement that fails is skipped, and the log shows exactly which statements ran.
''' </summary>
Public Class OnErrorResumeNextTests
    Private ReadOnly _log As New List(Of String)

    Private Sub L(message As String)
        _log.Add(message)
    End Sub

    Private Function Boom(name As String) As Integer
        L("eval " & name)
        Throw New InvalidOperationException(name)
    End Function

    Private Function Ok(name As String, value As Integer) As Integer
        L("eval " & name)
        Return value
    End Function

    Private Function Logged() As String
        Return String.Join(", ", _log)
    End Function

    Private Class Resource
        Implements IDisposable

        Private ReadOnly _log As List(Of String)

        Public Sub New(log As List(Of String))
            _log = log
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _log.Add("dispose")
        End Sub
    End Class

    Private Sub IfCondition()
        On Error Resume Next
        If Boom("if") = 1 Then
            L("in if body")
        Else
            L("in else body")
        End If
        L("after if")
    End Sub

    <Fact>
    Sub FailingIfConditionResumesInTheBranch()
        IfCondition()
        Assert.Equal("eval if, in if body, after if", Logged())
    End Sub

    Private Function ForLoopToTheLastValue(last As Byte) As Integer
        On Error Resume Next
        Dim n = 0
        For b As Byte = 254 To 255
            If b = 0 Then Exit For ' Would be reached if the step wrapped
            n += b
        Next
        For b As Byte = 254 To last
            If b = 0 Then Exit For
            n += b
        Next
        Return n
    End Function

    <Fact>
    Sub ForLoopSteppingPastTheLastValueResumesAfterTheLoop()
        Assert.Equal(2 * 509, ForLoopToTheLastValue(255))
    End Sub

    Private Function ForLoopToAString() As Integer
        On Error Resume Next
        Dim n = 0
        For i As Integer = 1 To "&H3"
            n += i
        Next
        Return n
    End Function

    <Fact>
    Sub ForLoopLimitCanBeAString()
        Assert.Equal(6, ForLoopToAString())
    End Sub

    Private Sub ElseIfCondition()
        On Error Resume Next
        If Ok("if", 0) = 1 Then
            L("in if body")
        ElseIf Boom("elseif") = 1 Then
            L("in elseif body")
        Else
            L("in else body")
        End If
        L("after if")
    End Sub

    <Fact>
    Sub FailingElseIfConditionResumesInItsBranch()
        ElseIfCondition()
        Assert.Equal("eval if, eval elseif, in elseif body, after if", Logged())
    End Sub

    Private Sub SingleLineIf()
        On Error Resume Next
        If Boom("if") = 1 Then L("in if body") Else L("in else body")
        L("after if")
    End Sub

    <Fact>
    Sub FailingSingleLineIfConditionResumesInTheBranch()
        SingleLineIf()
        Assert.Equal("eval if, in if body, after if", Logged())
    End Sub

    Private Sub WhileCondition()
        On Error Resume Next
        Dim n = 0
        While If(n < 2, Boom("while"), 0) = 1
            n += 1
            L("body " & n)
        End While
        L("after while")
    End Sub

    <Fact>
    Sub FailingWhileConditionEntersTheBody()
        WhileCondition()
        Assert.Equal("eval while, body 1, eval while, body 2, after while", Logged())
    End Sub

    Private Sub DoUntilCondition()
        On Error Resume Next
        Dim n = 0
        Do Until If(n >= 2, 1, Boom("until")) = 1
            n += 1
            L("body " & n)
        Loop
        L("after do")
    End Sub

    <Fact>
    Sub FailingDoUntilConditionEntersTheBody()
        DoUntilCondition()
        Assert.Equal("eval until, body 1, eval until, body 2, after do", Logged())
    End Sub

    Private Sub LoopUntilCondition()
        On Error Resume Next
        Dim n = 0
        Do
            n += 1
            L("body " & n)
        Loop Until If(n < 2, Boom("until"), 1) = 1
        L("after do")
    End Sub

    <Fact>
    Sub FailingLoopUntilConditionLeavesTheLoop()
        LoopUntilCondition()
        Assert.Equal("body 1, eval until, after do", Logged())
    End Sub

    Private Sub LoopWhileCondition()
        On Error Resume Next
        Dim n = 0
        Do
            n += 1
            L("body " & n)
        Loop While If(n < 2, Ok("while", 1), Boom("while")) = 1
        L("after do")
    End Sub

    <Fact>
    Sub FailingLoopWhileConditionLeavesTheLoop()
        LoopWhileCondition()
        Assert.Equal("body 1, eval while, body 2, eval while, after do", Logged())
    End Sub

    Private Sub StatementsInALoopBody()
        On Error Resume Next
        For i = 1 To 2
            L("a " & i)
            Boom("b" & i)
            L("c " & i)
        Next
        L("after for")
    End Sub

    <Fact>
    Sub FailingStatementInALoopBodyResumesWithTheNextStatement()
        StatementsInALoopBody()
        Assert.Equal("a 1, eval b1, c 1, a 2, eval b2, c 2, after for", Logged())
    End Sub

    Private Sub SelectHeader()
        On Error Resume Next
        Select Case Boom("select")
            Case 1
                L("case 1")
            Case Else
                L("case else")
        End Select
        L("after select")
    End Sub

    <Fact>
    Sub FailingSelectExpressionResumesAfterTheBlock()
        SelectHeader()
        Assert.Equal("eval select, after select", Logged())
    End Sub

    Private Sub SelectBody(value As Integer)
        On Error Resume Next
        Select Case value
            Case 1
                Boom("one")
                L("after one")
            Case Else
                L("other")
        End Select
        L("after select")
    End Sub

    <Fact>
    Sub FailingStatementInASelectBodyResumesInTheBody()
        SelectBody(1)
        Assert.Equal("eval one, after one, after select", Logged())
    End Sub

    Private Sub UsingBody()
        On Error Resume Next
        Using resource As New Resource(_log)
            L("using a")
            Boom("using")
            L("using c")
        End Using
        L("after using")
    End Sub

    <Fact>
    Sub FailureInAUsingBodyResumesAfterTheBlockAfterDisposing()
        UsingBody()
        Assert.Equal("using a, eval using, dispose, after using", Logged())
    End Sub

    Private Sub SyncLockBody()
        On Error Resume Next
        SyncLock _log
            L("lock a")
            Boom("lock")
            L("lock c")
        End SyncLock
        L("after lock")
    End Sub

    <Fact>
    Sub FailureInASyncLockBodyResumesAfterTheBlock()
        SyncLockBody()
        Assert.Equal("lock a, eval lock, after lock", Logged())
    End Sub

    Private Sub MultipleDeclarators()
        On Error Resume Next
        Dim a = Boom("a"), b = Ok("b", 2)
        L("a=" & a & " b=" & b)
    End Sub

    <Fact>
    Sub EachDeclaratorIsItsOwnResumePointAndTheLocalsStayInScope()
        MultipleDeclarators()
        Assert.Equal("eval a, eval b, a=0 b=2", Logged())
    End Sub

    Private Function ReturnThatFails() As Integer
        On Error Resume Next
        ReturnThatFails = 7
        Return Boom("ret")
        L("after return")
    End Function

    <Fact>
    Sub FailingReturnFallsThroughToTheReturnVariable()
        Assert.Equal(7, ReturnThatFails())
        Assert.Equal("eval ret, after return", Logged())
    End Sub

    Private Function OnlyReturnFails() As Integer
        On Error Resume Next
        Return Boom("only")
    End Function

    <Fact>
    Sub FailingReturnInAFunctionWithoutAReturnVariableReturnsTheDefault()
        Assert.Equal(0, OnlyReturnFails())
        Assert.Equal("eval only", Logged())
    End Sub

    Private Sub NestedBlocks(limit As Integer)
        On Error Resume Next
        For i = 1 To limit
            If i = 1 Then
                Dim value As Integer = Boom("nested")
                L("value " & value)
            End If
            L("end of " & i)
        Next
    End Sub

    <Fact>
    Sub DeclarationsInNestedBlocksAreGuardedToo()
        NestedBlocks(2)
        Assert.Equal("eval nested, value 0, end of 1, end of 2", Logged())
    End Sub

    Private Sub ErrorsStopBeingIgnoredAfterGoTo0()
        On Error Resume Next
        Boom("a")
        On Error GoTo 0
        L("after")
        Boom("b")
        L("unreachable")
    End Sub

    <Fact>
    Sub OnErrorGoTo0EndsTheGuarding()
        Assert.Throws(Of InvalidOperationException)(Sub() ErrorsStopBeingIgnoredAfterGoTo0())
        Assert.Equal("eval a, after, eval b", Logged())
    End Sub

    Private Sub StatementsBeforeOnErrorAreNotGuarded()
        L("before")
        Boom("early")
        On Error Resume Next
        L("unreachable")
    End Sub

    <Fact>
    Sub StatementsBeforeOnErrorPropagate()
        Assert.Throws(Of InvalidOperationException)(Sub() StatementsBeforeOnErrorAreNotGuarded())
        Assert.Equal("before, eval early", Logged())
    End Sub

    Private Sub Toggled(ignoreErrors As Boolean, stopIgnoring As Boolean)
        If ignoreErrors Then On Error Resume Next
        Boom("a")
        If stopIgnoring Then On Error GoTo 0
        L("b")
        Boom("c")
        L("d")
    End Sub

    <Fact>
    Sub ErrorsAreIgnoredOnlyWhenTheOnErrorStatementRan()
        Toggled(True, False)
        Assert.Equal("eval a, b, eval c, d", Logged())
        _log.Clear()
        Assert.Throws(Of InvalidOperationException)(Sub() Toggled(False, False))
        Assert.Equal("eval a", Logged())
    End Sub

    <Fact>
    Sub OnErrorGoTo0InsideAnIfStopsIgnoringErrors()
        Assert.Throws(Of InvalidOperationException)(Sub() Toggled(True, True))
        Assert.Equal("eval a, b, eval c", Logged())
    End Sub

    Private Sub DynamicConditionsAndLoops(ignoreErrors As Boolean)
        If ignoreErrors Then On Error Resume Next
        Dim n = 0
        If Boom("if") = 1 Then
            L("in if body")
        End If
        While If(n < 1, Boom("while"), 0) = 1
            n += 1
            L("body " & n)
        End While
        L("end")
    End Sub

    <Fact>
    Sub DynamicGuardsResumeInTheBranchAndTheLoopBody()
        DynamicConditionsAndLoops(True)
        Assert.Equal("eval if, in if body, eval while, body 1, end", Logged())
    End Sub

    <Fact>
    Sub DynamicGuardsLetErrorsPropagateWhenNotIgnoring()
        Assert.Throws(Of InvalidOperationException)(Sub() DynamicConditionsAndLoops(False))
        Assert.Equal("eval if", Logged())
    End Sub

    Private Function DynamicFunction(ignoreErrors As Boolean) As Integer
        If ignoreErrors Then On Error Resume Next
        Dim value As Integer = Boom("value")
        Return Ok("result", 4) + value
    End Function

    <Fact>
    Sub DynamicGuardsKeepHoistedLocalsAndReturns()
        Assert.Equal(4, DynamicFunction(True))
        Assert.Equal("eval value, eval result", Logged())
    End Sub

    Private Sub SelectWithVariableCases(value As Integer, limit As Integer)
        On Error Resume Next
        Select Case value
            Case limit To limit + 2
                L("range")
            Case Is > limit
                L("above")
            Case Else
                L("below")
        End Select
        Boom("after")
        L("end")
    End Sub

    <Fact>
    Sub SelectWithCasesThatAreNotConstantsStillRunsTheMatchingCase()
        SelectWithVariableCases(5, 5)
        SelectWithVariableCases(9, 5)
        SelectWithVariableCases(1, 5)
        Assert.Equal("range, eval after, end, above, eval after, end, below, eval after, end", Logged())
    End Sub

    Private Sub DeclarationInLoopKeepsItsValue()
        On Error Resume Next
        For i = 1 To 3
            Dim q As Integer = If(i = 1, 5, Boom("q" & i))
            Dim w As Integer
            If i = 1 Then w = 7
            L("i=" & i & " q=" & q & " w=" & w)
        Next
    End Sub

    <Fact>
    Sub LocalDeclaredInALoopKeepsItsPreviousValueWhenItsInitializerFails()
        DeclarationInLoopKeepsItsValue()
        Assert.Equal("i=1 q=5 w=7, eval q2, i=2 q=5 w=7, eval q3, i=3 q=5 w=7", Logged())
    End Sub

    Private Function BoomText(name As String) As String
        L("eval " & name)
        Throw New InvalidOperationException(name)
    End Function

    Private Sub CaseThrows(v As Integer)
        On Error Resume Next
        Select Case v
            Case Boom("first")
                L("body first")
            Case 2
                L("body 2")
            Case Else
                L("else")
        End Select
        L("after")
    End Sub

    <Fact>
    Sub FailingCaseExpressionEntersThatCaseAndSkipsTheLaterOnes()
        CaseThrows(2)
        CaseThrows(9)
        Assert.Equal("eval first, body first, after, eval first, body first, after", Logged())
    End Sub

    Private Sub CaseThrowsAfterAnother(v As Integer)
        On Error Resume Next
        Select Case v
            Case 2
                L("body 2")
            Case Boom("second")
                L("body second")
            Case Else
                L("else")
        End Select
        L("after")
    End Sub

    <Fact>
    Sub CasesBeforeAFailingCaseExpressionAreStillTried()
        CaseThrowsAfterAnother(2)
        CaseThrowsAfterAnother(9)
        Assert.Equal("body 2, after, eval second, body second, after", Logged())
    End Sub

    Private Sub CaseList(v As Integer)
        On Error Resume Next
        Select Case v
            Case 1, Boom("list")
                L("list body")
        End Select
        L("after")
    End Sub

    Private Sub CaseRelational(v As Integer)
        On Error Resume Next
        Select Case v
            Case 1
                L("one")
            Case Is > Boom("relational")
                L("relational body")
        End Select
        L("after")
    End Sub

    Private Sub CaseRange(v As Integer)
        On Error Resume Next
        Select Case v
            Case 1
                L("one")
            Case 5 To Boom("range")
                L("range body")
        End Select
        L("after")
    End Sub

    <Fact>
    Sub FailingExpressionsInAnyKindOfCaseClauseEnterTheCase()
        CaseList(1)
        CaseList(7)
        CaseRelational(1)
        CaseRelational(7)
        CaseRange(1)
        CaseRange(7)
        Assert.Equal("list body, after, eval list, list body, after, one, after, eval relational, relational body, after, one, after, eval range, range body, after", Logged())
    End Sub

    Private Sub CaseOnText(text As String)
        On Error Resume Next
        Select Case text
            Case "a"
                L("a")
            Case BoomText("text")
                L("text body")
        End Select
        L("after")
    End Sub

    <Fact>
    Sub FailingCaseExpressionOnAStringSelectEntersThatCase()
        CaseOnText("a")
        CaseOnText("b")
        Assert.Equal("a, after, eval text, text body, after", Logged())
    End Sub

    Private Sub CaseOnBoolean(v As Integer)
        On Error Resume Next
        Select Case True
            Case v = 1
                L("one")
            Case Boom("bool") = 2
                L("bool body")
        End Select
        L("after")
    End Sub

    <Fact>
    Sub FailingCaseExpressionOnABooleanSelectEntersThatCase()
        CaseOnBoolean(1)
        CaseOnBoolean(5)
        Assert.Equal("one, after, eval bool, bool body, after", Logged())
    End Sub

    Private Sub SelectExpressionAndCaseBothFail()
        On Error Resume Next
        Select Case Boom("select")
            Case Boom("case")
                L("body")
        End Select
        L("after")
    End Sub

    <Fact>
    Sub FailingSelectExpressionStillSkipsTheWholeSelect()
        SelectExpressionAndCaseBothFail()
        Assert.Equal("eval select, after", Logged())
    End Sub
End Class
