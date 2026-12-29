# ParadeDB for Entity Framework Core

The official [Entity Framework Core](https://learn.microsoft.com/en-us/ef/core/) integration for ParadeDB. Get started with the [setup guide](https://www.paradedb.com/docs/start/connect-your-app#ef-core).

## Requirements & Compatibility

| Component            | Supported |
| -------------------- | --------- |
| .NET                 | 10.0+     |
| EF Core              | 10.0+     |
| PostgreSQL           | 15+       |
| ParadeDB / pg_search | 0.28.1+   |

Disjunction max (`pdb.dismax`) and dynamic JSON indexing (`pdb.json_dynamic`) require ParadeDB 0.28.5 or later.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for development setup, running tests, linting, and the PR workflow.

## Support

If you're missing a feature or have found a bug, please open a [GitHub Issue](https://github.com/paradedb/efcore-paradedb/issues/new/choose). For community support, join the [ParadeDB Slack Community](https://paradedb.com/slack).

## Acknowledgments

We would like to thank the following members of the Entity Framework Core community for their valuable contributions during the development of this package:

- [Nandor Krizbai](https://github.com/nandor23) - Initial author of this project
- [Daniel Oliveira](https://github.com/daniel3303) - Creator of [ParadeDbEntityFrameworkCore](https://github.com/daniel3303/ParadeDbEntityFrameworkCore)

## License

ParadeDB for Entity Framework Core is licensed under the [MIT License](LICENSE).
