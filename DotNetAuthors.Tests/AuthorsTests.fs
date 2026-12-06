// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Tests.AuthorsTests

open DotNetAuthors
open DotNetAuthors.Authors
open DotNetAuthors.Json
open Xunit

let private Alice = { Name = "Alice"; Years = [| "2024-2026" |]; Contact = [| "alice@example.com" |]; Files = [| "a.txt" |] }
let private Bob = { Name = "Bob"; Years = [||]; Contact = [||]; Files = null }
let private Carol = { Name = "Carol"; Years = null; Contact = [| "carol@example.com" |]; Files = null }

let private Group(authors: Author[]): AuthorsGroup = { Authors = authors }

[<Fact>]
let ``Authors survive a JSON round trip``(): unit =
    let group = Group [| Alice; Bob; Carol |]
    let deserialized = Json.Deserialize<AuthorsGroup>(Json.Serialize group)
    Assert.Equal(group, nonNull deserialized)

[<Fact>]
let ``Equal data have no differences``(): unit =
    Assert.Empty(Compare (Group [| Alice; Bob |]) (Group [| Alice; Bob |]))

[<Fact>]
let ``Author order is ignored``(): unit =
    Assert.Empty(Compare (Group [| Alice; Bob; Carol |]) (Group [| Carol; Alice; Bob |]))

[<Fact>]
let ``Missing, unexpected and changed authors are reported``(): unit =
    let changedAlice = { Alice with Contact = [| "alice@example.org" |] }
    Assert.Equal<AuthorDifference>(
        [| Changed "Alice"; Missing "Bob"; Unexpected "Carol" |],
        Compare (Group [| Alice; Bob |]) (Group [| changedAlice; Carol |])
    )

[<Fact>]
let ``Duplicate authors are reported``(): unit =
    Assert.Equal<AuthorDifference>(
        [| Duplicate "Alice" |],
        Compare (Group [| Alice; Bob |]) (Group [| Alice; Bob; Alice |])
    )
