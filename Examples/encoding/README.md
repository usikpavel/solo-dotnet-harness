# Encoding demos

Fixtures for the demo section of the root README.

| File | What it is |
|---|---|
| `shift_jis.source.html` | UTF-8 source of a page; `serve.cs` serves it encoded as Shift_JIS |
| `serve.cs` | tiny local HTTP server for the Shift_JIS demo; `--once` exits after one request |
| `cjk.txt` | legitimate Chinese/Japanese/Korean text in UTF-8 |
| `cjk-cp866.txt` | the same text decoded as CP866 (mojibake), stored as UTF-8 |
| `console-utf8.cjk.json` | CJK profile for `Tools/console-utf8 suspect` |

Run from the repository root:

```cmd
dotnet run Examples\encoding\serve.cs
```

The server listens on `http://127.0.0.1:8099/shift_jis.html` until Ctrl+C.
