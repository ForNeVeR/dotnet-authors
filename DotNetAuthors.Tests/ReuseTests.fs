// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Tests.ReuseTests

open System.IO
open System.Threading.Tasks
open DotNetAuthors
open DotNetAuthors.Json
open TruePath
open Xunit

// REUSE-IgnoreStart
let private FileA = """SPDX-FileCopyrightText: 2024 Alice <alice@example.com>
SPDX-License-Identifier: MIT
"""

let private FileB = """SPDX-FileCopyrightText: 2025-2026 Alice <alice@example.com>
SPDX-FileCopyrightText: Bob
SPDX-License-Identifier: MIT
"""
// REUSE-IgnoreEnd

let private CollectFromTestFiles(includeFiles: bool): Task<AuthorsGroup> = task {
    let directory = Temporary.CreateTempFolder "DotNetAuthors.Tests"
    try
        do! File.WriteAllTextAsync((directory / "a.txt").Value, FileA)
        do! File.WriteAllTextAsync((directory / "b.txt").Value, FileB)
        return! Reuse.CollectAuthors directory (fun _ -> true) includeFiles
    finally
        Directory.Delete(directory.Value, recursive = true)
}

[<Fact>]
let ``Authors are collected from REUSE metadata``(): Task = task {
    let! result = CollectFromTestFiles false
    let expected = {
        Authors = [|
            { Name = "Alice"; Years = [| "2024-2026" |]; Contact = [| "alice@example.com" |]; Files = null }
            { Name = "Bob"; Years = [||]; Contact = [||]; Files = null }
        |]
    }
    Assert.Equal(expected, result)
}

[<Fact>]
let ``Authored files are included on request``(): Task = task {
    let! result = CollectFromTestFiles true
    let files = result.Authors |> Array.map(fun author -> author.Name, author.Files)
    Assert.Equal<(string * string[] | null)>(
        [| "Alice", [| "a.txt"; "b.txt" |]; "Bob", [| "b.txt" |] |],
        files
    )
}
