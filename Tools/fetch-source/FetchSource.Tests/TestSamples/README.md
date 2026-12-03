# TestSamples — реальные страницы для проверки кодировок

Байты первых 16 КБ архивных страниц (Internet Archive, вариант `id_` — без переупаковки и
перекодирования). В тестах `meta charset` вырезается, чтобы проверить автодетект; сами фикстуры
хранят страницу как есть.

| Каталог | Страница | Снимок | `meta` | Ожидаемая кодировка |
|---|---|---|---|---|
| ShiftJisPage | http://www.kantei.go.jp/ | 2005-06-01 | Shift_JIS | `shift_jis` |
| GbkPage | http://www.people.com.cn/ | 2008-06-01 | GB2312 | `gbk` |
| Big5Page | http://www.pchome.com.tw/ | 2005-06-01 | big5 | `big5` |
| EucKrPage | http://www.donga.com/ | 2008-06-01 | euc-kr | `euc-kr` |
| Cp1256Page | http://www.alriyadh.com/ | 2008-06-01 | windows-1256 | `cp1256` |
| Cp1250Page | http://www.idnes.cz/ | 2008-06-01 | windows-1250 | `cp1250` |

Файл в каждом каталоге — `page.raw`; расширение отмечено в `.gitattributes` как двоичное, чтобы git
не менял байты. Тесты — `FetchSource.Tests/EncodingProfileTests.cs`.
