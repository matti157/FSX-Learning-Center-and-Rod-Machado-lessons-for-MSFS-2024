# Contributing

Thank you for helping Rod teach again! This is a free mod made in spare time: every report, idea and fix is welcome.

## Reporting a problem

1. Look at the [open issues](../../issues) first: someone may have reported it already. If so, add what you know there (a 👍 helps too).
2. In the panel, choose **Commands → Report a problem → Make the zip**.
3. Open a [new issue](../../issues/new/choose) with the *Something does not work* form and attach the zip. Tell us which lesson, at what time, and what you did.

The logs do not contain your Windows user name or your pilot's name, but have a look before attaching them if you want.

Questions and ideas that are not a bug are welcome in [Discussions](../../discussions).

## Proposing a change

1. Open an issue (or comment on an existing one) to agree on the change before writing a lot of code.
2. Fork the repository and create a branch from `main`.
3. Build and test as explained in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md): `dotnet build` and `dotnet test` must pass.
4. Open a pull request, one topic per pull request, and fill in the template.

### Rules of the project

- **No content of FSX, FS2002, FS2004 or MSFS in the repository**: lessons, voice, texts, flights and charts are read from the user's own copy by the setup. Do not add files taken from the simulators.
- **Do not change third-party programs** to remove licence checks, and do not get around the protections of MSFS (no decompiling, no memory dumps, no opening of `.fsarchive` files).
- **No personal data** in code, logs, screenshots or commit messages.
- The FSX lesson scripts stay as Rod wrote them: differences of MSFS 2024 are handled with patches (`KnownPatches`, see *Conventions* in the developer guide), and told to the pilot in the *FSX differences* tab.
- The panel runs in Coherent GT (the HTML engine of MSFS): read the limits in *How it works* of the developer guide before changing `wwwroot`.
- Keep the style of the existing code. User texts are in English.

By contributing you agree that your contribution is released under the [MIT license](LICENSE).

## Code of conduct

Be kind: see the [code of conduct](CODE_OF_CONDUCT.md).
