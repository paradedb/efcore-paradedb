# Changelog

All notable changes to this project will be documented in this file. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.14.0] - 2026-12-29

### Added

- Combine search predicates with `pdb.dismax` and an optional tie breaker.
- Index JSON fields with ordered `pdb.json_dynamic` rules.

## [0.13.0] - 2026-12-21

### Fixed

- Keep distinct filters when projecting multiple `AggFilter` or `AggFilterOver` calls with the same aggregation.

## [0.12.0] - 2026-12-20

### Added

- Inspect a query plan without running the query with `query.ExplainAsync()`.

## [0.11.0] - 2026-12-20

### Added

- Create a ParadeDB index on an existing table without running migrations with `Database.CreateParadeDbIndexAsync`.

## [0.10.0] - 2026-12-20

### Added

- Read the creation time of an index with `Database.IndexCreatedAt`. Older indexes may return a null timestamp.
- Match a set of numeric values with `EF.Functions.TermSet`.

## [0.9.0] - 2026-12-15

### Changed

- **Breaking:** Require ParadeDB / pg_search 0.28.1 or newer.
- `VectorInfo`, `VectorConfig` and `VectorEstimatorInfo` call the `pdb` functions in place of the `paradedb` ones, which ParadeDB has deprecated.
- `VerifyAllIndexes()` now returns `IQueryable<VerifyAllIndexesResult>` with `SchemaName` and `IndexName` alongside the existing check fields.
- `IndexInfo.IndexRelId` now uses `uint` to read PostgreSQL `oid` values with Npgsql.

### Fixed

- Return `double?` from `L2Distance`, `CosineDistance` and `InnerProduct` so projections can represent SQL NULL.

## [0.8.0] - 2026-12-08

### Added

- Support for PostgreSQL 19.
- Support for native `pdb.vector` columns alongside existing pgvector columns.
- Support for proximity exclusion with `pdb.prox_not`.
- Synonym expansion diagnostics for inspecting tokens and their alternatives.

### Changed

- **Breaking:** Require ParadeDB / pg_search 0.28.0 or newer.
- The pgvector extension is now optional.
- Native vectors use `HasColumnType("pdb.vector(n)")`. Keep `HasColumnType("vector(n)")` for existing pgvector columns.

## [0.7.0] - 2026-11-21

### Added

- Support .NET 11 and EF Core 11.

### Changed

- **Breaking:** Require .NET 10 and EF Core 10 or newer. Microsoft ended support for EF Core 8 and 9.

## [0.6.0] - 2026-11-19

### Added

- Synonym search using `Pdb.Expand`, which expands the text of `MatchAny`, `MatchAll`, `Phrase` and `Parse` with the rules of a synonym table.
- `EF.Functions.ExplainScore`, which explains the BM25 score of a row as JSON.
- Optional `ParadeDB.VectorData` package for cosine vector search through Microsoft's `IVectorSearchable<TRecord>` over an existing EF Core query.

### Changed

- **Breaking:** Require ParadeDB 0.27.0 or newer.
- **Breaking:** Rename `HasMaxLeafSize` to `HasTargetLeafSize`. Configure index-wide quantization with `HasVectorQuantization(0)` or explicit layer widths such as `HasVectorQuantization([1, 4])`.

## [0.5.0] - 2026-10-16

### Added

- Cross-group facets using `EF.Functions.CombineAggOver`.

### Changed

- **Breaking:** Require ParadeDB 0.26.2 or newer.

## [0.4.0] - 2026-10-07

### Added

- Index partitioning, target segment count, and vector quantization configuration.
- Vector storage, configuration, and estimator diagnostics, plus aggregation visibility modes.
- Snippet-position pagination with `limit` and `offset`.
- Index layer sizes, background layer sizes, and mutable segment row limits.
- Index search tokenizer configuration.

### Changed

- **Breaking:** Create indexes without an implicit key field and remove legacy key-field migration annotations. Require ParadeDB 0.26.0 or newer.
- **Breaking:** Update vector index build options to `HasTrainingSampleRatio` and `HasMaxLeafSize` for ParadeDB 0.26.0 and remove the obsolete cluster replication option.

## [0.3.0] - 2026-08-04

### Added

- Vector index build options on ParadeDB indexes: `HasCentroidRatio`,
  `HasTrainingSamplesPerCentroid`, and `HasClusterReplication` emit the
  `centroid_ratio`, `training_samples_per_centroid`, and `cluster_replication`
  `WITH` options in index DDL.

## [0.2.0] - 2026-08-04

### Added

- Native vector search support: `vector(n)` column mapping for `float[]`
  properties, vector fields with metric operator classes in
  ParadeDB indexes (`HasField(..., VectorMetric)`), and the `L2Distance`,
  `CosineDistance`, and `InnerProduct` distance functions.

### Changed

- **Breaking**: `HasBm25Index` and `Bm25IndexBuilder<TEntity>` are renamed to
  `HasParadeDbIndex` and `ParadeDbIndexBuilder<TEntity>`, the `ParadeDB:Bm25*`
  model annotations are renamed to `ParadeDB:Index*`, and index DDL now always
  emits `USING paradedb`. This release requires pg_search 0.25.0+.

## Fixed

- Correctly quote upper case column names in index creation statements.

## [0.1.2] - 2026-07-14

## Changed

- Updated documentation and copy

## [0.1.1] - 2026-06-01

## Added

- Added a dedicated README that can be properly rendered on NuGet.

## [0.1.0] - 2026-06-01

### Added

- Support for the ParadeDB query language, index management, and diagnostics.

[0.14.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.13.0...v0.14.0
[0.12.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.11.0...v0.12.0
[0.11.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.10.0...v0.11.0
[0.10.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.9.0...v0.10.0
[0.9.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.3.0...v0.4.0
[0.2.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.1.2...v0.2.0
[0.1.2]: https://github.com/paradedb/efcore-paradedb/compare/v0.1.1...v0.1.2
[0.1.1]: https://github.com/paradedb/efcore-paradedb/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/paradedb/efcore-paradedb/compare/v0.1.0
