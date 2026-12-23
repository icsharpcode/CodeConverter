## Before making changes
1. Raise an issue against the repo to give room for discussion.
2. Clone the repo and write a test case - copy the closest existing test as a starting point (or look for one converting the other way).
3. Check how the code in the opposite conversion works - there may already be a solution to the problem.
4. Implement a solution. If it involves a lot of code changes, discuss on the issue to avoid conflicts and check it's the best approach before putting lots of work in.
5. Add a line to the Unreleased section of CHANGELOG.md. Put it next to a related entry, or at a random place in the list, rather than at the end: lines that several branches add in the same place conflict on GitHub.

## Deciding what the output should be
Sometimes it's hard to figure out the "correct" conversion for some code. Our priorities are to generate
1. Code that behaves the same at runtime (excluding use of reflection) or a compile error where we can't do that
2. Code that has the same public API - avoiding binary-level and source-level breaks (this could actually be a library option)
3. Idiomatic "good" code in the target language
4. Code easy to refactor to even more idiomatic "good" code (not done automatically because it affects one of the above)
5. Code that resembles the input

Example:
VB sets a function return type to be "Object" if not specified. 

If that function isn't on a public API, we could choose a more specific type if we're sure it's valid.

If that function is on a public API, we could make internal callers use a different method with a specific type, and have the public method just call through to that method. We may want to flag such cases with an attribute, comment or #warning pragma encouraging refactoring to remove the "Object" overload if it's not required by public API consumers.

## Test types
See [Tests/Readme.md](https://github.com/icsharpcode/CodeConverter/blob/master/Tests/Readme.md), including [how to keep tests and code cross-platform](https://github.com/icsharpcode/CodeConverter/blob/master/Tests/Readme.md#cross-platform-windows-and-linux) (line endings: git + tests; path separators: production code)

## How to get started changing code
In ProjectConversion, you'll see there's a separate entry point for the online snippet converter which:
* Attempts to create a valid syntax tree to convert
* Adds a bunch of default references and imports

The majority of the work happens in the heart of the converter which is based around a visitor pattern with a method for each syntax type. If you don't know what a Syntax Tree is, that's definitely worth [looking up](https://docs.microsoft.com/en-us/dotnet/csharp/roslyn-sdk/work-with-syntax#syntax-trees). There are lots of tests, set a breakpoint somewhere like `VisitCompilationUnit`, then run them in debug mode. If you step through the code, you'll see how it walks down the syntax tree converting piece by piece. If you want to find the name of the syntax for some specific code, use [Roslyn Quoter](https://roslynquoter.azurewebsites.net/). 

See the main 3 visitors containing a method for each bit of syntax (e.g. for an if statement):
* https://github.com/icsharpcode/CodeConverter/blob/master/CodeConverter/CSharp/DeclarationNodeVisitor.cs
* https://github.com/icsharpcode/CodeConverter/blob/master/CodeConverter/CSharp/MethodBodyExecutableStatementVisitor.cs
* https://github.com/icsharpcode/CodeConverter/blob/master/CodeConverter/CSharp/ExpressionNodeVisitor.cs

There are some surrounding visitors which keep cross-cutting details out of the way of the main body of code.
After conversion, the roslyn simplifier runs to tidy up the code, removing redundant qualification etc.

Always try to understand the root problem and find the general place to apply a fix that covers or helps with related cases. Example here: https://github.com/icsharpcode/CodeConverter/issues/557

### Example of finding where to put a breakpoint

If you look at the syntax tree of the input code you can see the names of the problematic part. There will be a "Visit..." method for most syntax types. If one doesn't exist, just pick the next one up the tree, and step in from that point.
![image](https://github.com/icsharpcode/CodeConverter/assets/2490482/5ff25972-b795-447b-861f-1fe955ca4d3c)
(source: https://sharplab.io/#v2:DYLgbgRgNALiCGBnGUAmIDUAfACgVwmAEsBjAAgGFglEyBpAUwE8B3AewCdUA5eAWwYBYAFBkxZAMoFJACgCUI8UrIBxNgBU2ZANoAzIgDt4wYEwC6IvYeOmzIRcrFrNOiTAYAHC8O1vPdhzEAUQNUSQIRELCqGiA===)

https://github.com/icsharpcode/CodeConverter/blob/0647b8d2056b1a7d0fc110290caff50b55cdc3f3/CodeConverter/CSharp/MethodBodyExecutableStatementVisitor.cs#L728-L737

## For documentation, prefer:
* Anything process/project related to be visible on GitHub (e.g. these bullet points)
* Anything code-related (i.e. why things are done a certain way, or broad overviews) to be xmldoc in the relevant part of code
* Anything code-behaviour related to be in a test wherever possible

I have a preference for a small amount of good documentation over a large amount of bad documentation.
At the moment there's just a very small amount of first draft documentation. Consider this a request for feedback on what's most confusing.

## Implementation advice
* Always try to convert directly between the VB and C# model, avoid converting then post-processing the converted result. This prevents the code getting tangled interdependencies, and means you have the full semantic model available to make an accurate conversion.
* Aim to use symbols rather than syntax wherever possible. Remember, lots of the problems you need to solve have already been solved by the compiler - finding it is the hard part. Sometimes you've just got to look at [its source code](https://github.dev/dotnet/roslyn).
* Avoid using the `SyntaxFactory.Parse*` methods in general - it leads to getting mixed up between which language a string is from, and means you don't learn how the syntax trees are formed. You can use https://roslynquoter.azurewebsites.net/ to help find the correct methods to use, and [Syntax Vizualizer](https://marketplace.visualstudio.com/items?itemName=VisualStudioProductTeam.NETCompilerPlatformSDK) or [sharplab website](https://sharplab.io/#v2:EYLgtghgzgLgpgJwDQBsQDdhJiaMkAmIA1AD4CSYADgPYIxQAEAygJ6xxgCwAUAGIIAlnAB2BRgGEU0JgBU4sKTN6NVjAApD0EeI2AQAxgGtBIgOZ9hKcQEEmAUXSiYACQhiUiFWvUBXYCiCBpK+sDRgjI7OjACyrFEiMIx2kU6Jbh5ePGo5yQQEGQSeCAAUAEKsAGoQKIzaKL5wyQ5pru5FiACU3rm5+samFlbiALyMANoAInCeZjpwALoAdBLhwKZwJf0m5pYzBEh1NY3d2b2RYnkF7cU9uQBKnDROhcXlVTVHDU0pCW2ZCFO5z6hh2Q32jDGUxmcDm8GWjzAz0220Ge2sh3qJzuOXsl0RyNeWWB9wggigcD+72qtQpYkQzUYAHlgAArOAGfCMCo0xg/FrOGwIMxQIHAtSo3bDAD8JTpBEQhzgYt6ePEpPJlNadzVqWcdz8ASCLH8jEeFJgJRVIIGUohYwAcjQYAALQY6y7Mfy8XVKKBQIA===) to visualize the syntax tree.

* Conversion errors should generally be made to result in a compile error. Simply throwing an exception anywhere will achieve this.

## Moving away from legacy patterns in the code
* Just do: The code currently cares about both a correct conversion, **and** creating readable output in many places. But since we've introduced [`ReduceAsync`](https://docs.microsoft.com/en-us/dotnet/api/microsoft.codeanalysis.simplification.simplifier?view=roslyn-dotnet), it's generally best to fully qualify and parenthesize things and allow it to be auto-simplified later.
* Just do: The code currently makes heavy use of reading the syntax tree. In the vast majority of cases, we should move to using ISymbol and IOperation available from the semantic model. We should also be using `GetCsSymbolOrNull` in some cases where there's a possibility of the CSharp model having different information (though bear in mind it will often be null when there's even a minor compilation issue in the source, so we need a fallback).
* Prefer the symbol and type APIs (`GetTypeInfo`, `GetSymbolInfo`, `ISymbol`) over `GetOperation` where they answer the question: building and walking IOperation trees is noticeably slower, so reserve it for things only operations expose (e.g. the implicit conversion or argument shape of an expression).
* Investigate: The code heavily uses SyntaxFactory at the moment. In future I intend to make further use of [`SyntaxGenerator`](https://docs.microsoft.com/en-us/dotnet/api/microsoft.codeanalysis.editing.syntaxgenerator?view=roslyn-dotnet).

## Resources
* Lots of high level Roslyn introductions exist, e.g. https://docs.microsoft.com/en-us/dotnet/csharp/roslyn-sdk/ Getting deep information is a lot harder. If you see good resources, PR them to this document!
* To visualize syntax trees, use [Syntax Vizualizer](https://marketplace.visualstudio.com/items?itemName=VisualStudioProductTeam.NETCompilerPlatformSDK), [sharplab website](https://sharplab.io/#v2:EYLgtghgzgLgpgJwDQBsQDdhJiaMkAmIA1AD4CSYADgPYIxQAEAygJ6xxgCwAUAGIIAlnAB2BRgGEU0JgBU4sKTN6NVjAApD0EeI2AQAxgGtBIgOZ9hKcQEEmAUXSiYACQhiUiFWvUBXYCiCBpK+sDRgjI7OjACyrFEiMIx2kU6Jbh5ePGo5yQQEGQSeCAAUAEKsAGoQKIzaKL5wyQ5pru5FiACU3rm5+samFlbiALyMANoAInCeZjpwALoAdBLhwKZwJf0m5pYzBEh1NY3d2b2RYnkF7cU9uQBKnDROhcXlVTVHDU0pCW2ZCFO5z6hh2Q32jDGUxmcDm8GWjzAz0220Ge2sh3qJzuOXsl0RyNeWWB9wggigcD+72qtQpYkQzUYAHlgAArOAGfCMCo0xg/FrOGwIMxQIHAtSo3bDAD8JTpBEQhzgYt6ePEpPJlNadzVqWcdz8ASCLH8jEeFJgJRVIIGUohYwAcjQYAALQY6y7Mfy8XVKKBQIA===) and [Rolsyn Quoter](https://roslynquoter.azurewebsites.net/)
* Understanding VB/C# differences:
 * https://en.wikipedia.org/wiki/Comparison_of_C_Sharp_and_Visual_Basic_.NET#Features_of_Visual_Basic_.NET_not_found_in_C#
 * https://anthonydgreen.net/2019/02/12/exhausting-list-of-differences-between-vb-net-c/
 * Roslyn source for [CSharp binder](https://github.com/dotnet/roslyn/blob/main/src/Compilers/CSharp/Portable/Binder/Binder_Expressions.cs) vs [VB binder](https://github.com/dotnet/roslyn/blob/main/src/Compilers/VisualBasic/Portable/Binding/Binder_Expressions.vb)

## Codebase details
* All parallelism is controlled by Env.MaxDop. When a debugger is attached to a debug build, it sets parallelism to 1. If you're seeing a transient issue when the debugger isn't attached but can't reproduce the issue with the debugger, set this to a large number instead.
* The worst part of the code is the query syntax conversion. It's just evolved messily to cover basic cases. To comprehensively cover the syntax would need a proper architecture defined to match how the queries are formed. For an example of other code that solves a similar query syntax problem, see ILSpy's [`CSharpDecompiler`](https://github.com/icsharpcode/ILSpy/blob/e189ad9ca301142b9134c2839e416199cbd3360e/ICSharpCode.Decompiler/CSharp/Transforms/IntroduceQueryExpressions.cs)
* There are a few areas where different special cases collide which are incredibly difficult to reason about all cases. Function hoisting and select case statements are some examples which need care. If major work is required, they'll need some extra test cases adding and refactoring to separate the concerns.

## LLM use

LLM-written code is totally fine if it meets the same standards as a human, for a start: no *superfluous* comments and doesn't infringe copyright.
In the world of LLMs it's more important to articulate in the PR your understanding of the issue and fix. e.g. "the semantic model was empty here due to a syntax error, so this is a fallback for that case". If you have the LLM write that bit too, please be clear about that in particular.

Some issues I think will work well for a coding agent are labelled: [Good for coding agent](https://github.com/icsharpcode/CodeConverter/issues?q=is%3Aissue%20state%3Aopen%20label%3A%22Good%20for%20coding%20agent%22)

Tips:
* It'd be good to put the LLM model you used so we can see what works well with different models.
* The closer it is to fully AI generated, the more wortwhile it is showing the prompts used.

Example most basic prompt:
```
Issue #803: Add a unit test in the existing style for this bug and fix it. Think carefully about the root cause and the optimal way to meet the project's contributing.md guidelines before solving. Iterate solely based on the guidance in the repository as much as possible, taking decisions and documenting them rather than asking for help.

Always run the tests when you think you're done. If your changes fix the targeted test, but some others fail, the key thing is to understand whether the test failures have valid output that just textually differs. If so, we can update the expectation. But we must be sure it's a good conversion by the contributing guidelines. Issue link: https://github.com/icsharpcode/CodeConverter/issues/803
```

If you find you're repeating bits of a prompt, I'm also open to PRs for a agents.md/claude.md (or other project files) that consistently produces good results with minimal rework for the model you use.

## Roslyn versions

The core library and Visual Studio extension target the Roslyn version matching the oldest supported version of VS. This avoids introducing compatibility issues. If there are newer APIs needed though, we'll weigh up the pros and cons. 
