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

[<Fact>]
let ``Authors are collected from REUSE metadata``(): Task = task {
    let directory = Temporary.CreateTempFolder "DotNetAuthors.Tests"
    try
        do! File.WriteAllTextAsync((directory / "a.txt").Value, FileA)
        do! File.WriteAllTextAsync((directory / "b.txt").Value, FileB)

        let! result = Reuse.CollectAuthors directory (fun _ -> true)

        let expected = {
            Authors = [|
                { Name = "Alice"; Years = [| "2024-2026" |]; Contact = [| { Url = "alice@example.com" } |] }
                { Name = "Bob"; Years = [||]; Contact = [||] }
            |]
        }
        Assert.Equal(expected, result)
    finally
        Directory.Delete(directory.Value, recursive = true)
}
