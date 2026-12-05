// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Json

open System.Text.Encodings.Web
open System.Text.Json

type AuthorContact = {
    Url: string
}

type Author = {
    Name: string
    Years: string[]
    Contact: AuthorContact[]
}

type AuthorsGroup = {
    Authors: Author[]
}

type GitAuthorEntry = {
    Name: string | null
    Email: string | null
}

type GitFileEntry = {
    Path: string
    Authors: GitAuthorEntry[]
}

type GitFilesFile = {
    Files: GitFileEntry[]
}

let Options =
    JsonSerializerOptions(
        JsonSerializerDefaults.Web,
        WriteIndented = true,
        // The output is not meant to be embedded into HTML, so keep non-ASCII names and symbols like '+' readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    )

let Serialize<'T>(value: 'T): string = JsonSerializer.Serialize(value, Options)
