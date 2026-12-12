; Unshipped analyzer release
; https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
PSG0001 | Passenger | Warning | IdentifierLiterals
PSG0002 | Passenger | Warning | AsyncVoidMethods
PSG0003 | Passenger | Warning | AsyncVoidLambdas
PSG0004 | Passenger | Warning | BlockingWaits
PSG0005 | Passenger | Warning | CatchAlls
PSG0006 | Passenger | Warning | BareTaskRuns
PSG0007 | Passenger | Warning | ProcessEnds
PSG0008 | Passenger | Warning | BareJsonReads
PSG0009 | Passenger | Warning | FileMovesOver
PSG0010 | Passenger | Warning | BareParallelLoops
PSG0011 | Passenger | Warning | CultureNumbers
PSG0012 | Passenger | Disabled | UnextractedWords
PSG0013 | Passenger | Warning | WordsComparisons
PSG0014 | Passenger | Disabled | AgentsWords
PSG0015 | Passenger | Warning | WordsGivenAsObjects
PSG0016 | Passenger | Disabled | UnwordedFailures
PSG0017 | Passenger | Disabled | WordsThroughStrings
PSG0018 | Passenger | Warning | LinkChains
PSG0019 | Passenger | Warning | CultureText
PSG0020 | Passenger | Warning | CultureReads
PSG0021 | Passenger | Warning | TextCutsByHand
PSG9001 | Passenger | Error | ResourceKeys
PSG9002 | Passenger | Error | StyleClassNames
PSG9003 | Passenger | Error | WordsResources
PSG9004 | Passenger | Error | WordsResources
PSG9005 | Passenger | Error | SupportedVersionsClass
