// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Json

open System.Text.Encodings.Web
open System.Text.Json
open System.Text.Json.Serialization

type Author = {
    Name: string
    /// The years from the copyright notices; null (and thus omitted from the output) if the source doesn't provide them.
    Years: string[] | null
    Contact: string[]
    /// Files authored by this author; null (and thus omitted from the output) unless requested.
    Files: string[] | null
}

type AuthorsGroup = {
    Authors: Author[]
}

let Options =
    JsonSerializerOptions(
        JsonSerializerDefaults.Web,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // The output is not meant to be embedded into HTML, so keep non-ASCII names and symbols like '+' readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    )

let Serialize<'T>(value: 'T): string = JsonSerializer.Serialize(value, Options)

let Deserialize<'T when 'T: not struct and 'T: not null>(json: string): 'T | null = JsonSerializer.Deserialize<'T>(json, Options)
