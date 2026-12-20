// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Tests.ConfigTests

open System
open System.Threading.Tasks
open DotNetAuthors
open TruePath
open TruePath.SystemIo
open Xunit

[<Fact>]
let ``GroupingMode.Read fails when defaultAuthorGroup is set without groupingMode``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
# Invalid configuration: the default grouping mode doesn't accept the author group
defaultAuthorGroup: "Example contributors <https://example.com/project>"
"""
    do! file.WriteAllTextAsync yaml
    let! ex = Assert.ThrowsAsync(fun () -> GroupingMode.Read file)
    Assert.Contains("defaultAuthorGroup must not be set when groupingMode is NoGrouping", ex.Message)
}

[<Fact>]
let ``GroupingMode.Read fails when defaultAuthorGroup is set for NoGrouping``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
defaultAuthorGroup: "Example contributors <https://example.com/project>"
groupingMode: NoGrouping
"""
    do! file.WriteAllTextAsync yaml
    let! ex = Assert.ThrowsAsync(fun () -> GroupingMode.Read file)
    Assert.Contains("defaultAuthorGroup must not be set when groupingMode is NoGrouping", ex.Message)
}

[<Fact>]
let ``GroupingMode.Read parses groupingMode``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
# Expectation: the key names are camelCase in YAML
defaultAuthorGroup: "Example contributors <https://example.com/project>"
groupingMode: GroupNewContributions
"""
    do! file.WriteAllTextAsync yaml
    let! config = GroupingMode.Read file
    Assert.Equal(GroupingMode.GroupNewContributions "Example contributors <https://example.com/project>", config)
}

[<Fact>]
let ``GroupingMode.Read parses explicit NoGrouping``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
groupingMode: NoGrouping
"""
    do! file.WriteAllTextAsync yaml
    let! config = GroupingMode.Read file
    Assert.Equal(GroupingMode.NoGrouping, config)
}

[<Fact>]
let ``GroupingMode.Read fails when defaultAuthorGroup is missing for a grouping mode``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
# Invalid configuration: the grouping mode requires the author group
groupingMode: GroupEverything
"""
    do! file.WriteAllTextAsync yaml
    let! ex = Assert.ThrowsAsync(fun () -> GroupingMode.Read file)
    Assert.Contains("defaultAuthorGroup is required when groupingMode is GroupEverything", ex.Message)
}

[<Fact>]
let ``GroupingMode.Read defaults to NoGrouping without any known settings``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
someOtherField: "value"
"""
    do! file.WriteAllTextAsync yaml
    let! config = GroupingMode.Read file
    Assert.Equal(GroupingMode.NoGrouping, config)
}

[<Fact>]
let ``GroupingMode.Read returns NoGrouping when the file is missing``(): Task = task {
    let file = Temporary.SystemTempDirectory() / $"{Guid.NewGuid()}.yml"
    let! config = GroupingMode.Read file
    Assert.Equal(GroupingMode.NoGrouping, config)
}
