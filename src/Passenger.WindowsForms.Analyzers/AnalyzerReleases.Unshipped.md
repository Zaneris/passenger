; Every id of the package's, by what it is about, in this one place: look here before giving a new one, as each stays what it is for good.
; PWF0001 to PWF0099 are the build step's (tools/Passenger.WindowsForms.Build and the targets). The analyzers' are PWF10xx for
; Windows' own functions and components, PWF11xx for .NET's members only Windows has, PWF12xx for other programs, PWF13xx
; for paths, PWF14xx for packages. PWF1004, a COMReference in a project, is told by the targets, PWF1401, a package that calls
; what only Windows has, by the build step.

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
PWF1001 | OffWindows | Info | WindowsCalls
PWF1002 | OffWindows | Info | WindowsCalls
PWF1003 | OffWindows | Info | WindowsComponents
PWF1101 | OffWindows | Info | WindowsMembers
PWF1102 | OffWindows | Info | WindowsMembers
PWF1201 | OffWindows | Info | WindowsPrograms
PWF1301 | OffWindows | Info | CutPaths
