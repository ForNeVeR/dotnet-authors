module DotNetAuthors.Tests.CommandTests

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.Threading.Tasks
open DotNetAuthors
open DotNetAuthors.Commands
open DotNetAuthors.Commits
open FVNever.Reuse
open TruePath
open Xunit

let private Contribution name email year =
    { Name = name; Email = email; Date = DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero) }

[<Fact>]
let ``UpdateCopyrightStatements should generate a new entry``(): unit =
    let existing = Array.empty
    let contributors = [|
        Contribution "John" "john@example.com" 2020
    |]
    let expected = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(expected, UpdateCopyrightStatements existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements should update the entry year``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
    |]
    let expected = [|
        CopyrightNotice.Parse "2020-2021 John <john@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(expected, UpdateCopyrightStatements existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements should replace an entry with a group entry``(): unit =
    failwithf "TODO"

[<Fact>]
let ``UpdateCopyrightStatements should not replace an identical entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2020
    |]
    Assert.Empty(UpdateCopyrightStatements existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements should not replace a contained entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020, 2026 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2026
    |]
    Assert.Empty(UpdateCopyrightStatements existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements orders notices by first contribution date``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 Zed <z@example.com>"
        CopyrightNotice.Parse "2021 Bob <b@example.com>"
        CopyrightNotice.Parse "2019 Alice <a@example.com>"
    |]
    let contributors = [|
        Contribution "Bob" "b@example.com" 2022
        Contribution "Alice" "a@example.com" 2023
        Contribution "Carol" "c@example.com" 2021
    |]
    let expected = [|
        CopyrightNotice.Parse "2019-2023 Alice <a@example.com>"
        CopyrightNotice.Parse "2020 Zed <z@example.com>"
        CopyrightNotice.Parse "2021 Carol <c@example.com>"
        CopyrightNotice.Parse "2021-2022 Bob <b@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(expected, UpdateCopyrightStatements existing contributors)

[<Fact>]
let ``WriteAuthorMetadata works correctly``(): Task = task {
    let configuration = {
        DefaultAuthorGroup = "LogList contributors <https://github.com/codingteam/loglist>"
        GroupingMode = GroupingMode.GroupEverything
    }

    let! repo = TestFramework.CloneLogList()

    let repository = Git.Repository repo
    do! WriteAuthorMetadata(configuration, repository)

    let! data = ReuseDirectory.ReadEntries repo
    let readMePath = repo / "README.md"
    let readMeFileData = data |> Seq.filter(fun x -> x.Path = readMePath) |> Seq.exactlyOne
    Assert.Equal(
        ReuseFileEntry(
            readMePath,
            ImmutableArray.Create "MIT",
            ImmutableArray.Create(
                CopyrightNotice.Parse "2014-2025 LogList contributors <https://github.com/codingteam/loglist>"
            )
        ), readMeFileData
    )
}

[<Fact>]
let ``PatchMetadata provides a correct patch``(): unit =
    let path x = AbsolutePath.CurrentWorkingDirectory / x
    let originalData = [|
        ReuseFileEntry(
            path "1",
            ImmutableArray.Create("MIT", "Apache-2.0"),
            ImmutableArray.Create(CopyrightNotice.Parse "2021-2025 Test <test@example.com>")
        )
        ReuseFileEntry(
            path "2",
            ImmutableArray.Create("MIT"),
            ImmutableArray.Create(
                CopyrightNotice.Parse "2021 Test <test@example.com>",
                CopyrightNotice.Parse "2025 Test <test@example.com>"
            )
        )
        ReuseFileEntry(
            path "3",
            ImmutableArray.Create("MIT"),
            ImmutableArray.Create(
                CopyrightNotice.Parse "2021 Test <test@example.com>",
                CopyrightNotice.Parse "2025 Test <test@example.com>"
            )
        )
    |]
    let authorData = Dictionary [|
        let year x = DateTimeOffset(x, 1, 1, 0, 0, 0, TimeSpan.Zero)
        let entry p y =
            KeyValuePair(
                path p,
                HashSet([|{ Date = year y; Name = "Test"; Email = "test@example.com" }|])
            )
        entry "1" 2025
        entry "2" 2023
        entry "4" 2023
    |]
    let expectedResult = [|
        ReuseFileEntry(
            path "2",
            ImmutableArray.Create("MIT"),
            ImmutableArray.Create(CopyrightNotice.Parse "2021-2025 Test <test@example.com>")
        )
        ReuseFileEntry(
            path "4",
            ImmutableArray.Create(),
            ImmutableArray.Create(CopyrightNotice.Parse "2023 Test <test@example.com>")
        )
    |]

    Assert.Equal(expectedResult, PatchMetadata originalData authorData |> Seq.sortBy _.Path.Value)
