# Publikacja strony

Strona leży w folderze `site/`: angielska pod adresem `/`, polska pod `/pl/`. To zwykły HTML, bez budowania. Najwygodniej opublikować ją za darmo na Cloudflare Pages.

| | Cloudflare Pages | GitHub Pages |
| --- | --- | --- |
| Prywatne repozytorium za darmo | tak | nie |
| Publikacja z folderu `site/` | tak | tylko przez workflow, bo z gałęzi można wybrać tylko `/` albo `/docs` |
| Minuty GitHub Actions | nie używa | używa przy publikacji przez workflow (w publicznym repozytorium za darmo) |

## Zanim opublikujesz

Przyciski „Pobierz” prowadzą do GitHub Releases. Zadziałają dopiero, gdy:

1. Repozytorium jest publiczne: na GitHubie **Settings → General → Danger Zone → Change visibility**.
2. Istnieje opublikowane wydanie. Tworzy je tag:

   ```bash
   git fetch origin
   ```

   ```bash
   git tag v0.1.0 origin/main
   ```

   ```bash
   git push origin v0.1.0
   ```

Kolejność ma znaczenie: w publicznym repozytorium GitHub Actions jest darmowe, więc wydanie nie zużyje limitu minut.

## Cloudflare Pages

1. Załóż darmowe konto na [dash.cloudflare.com](https://dash.cloudflare.com) i otwórz **Workers & Pages**.
2. Wybierz **Create application**. Na dole ekranu wybierz **Get started** albo **Continue to Pages**, a potem **Import an existing Git repository**. Cloudflare domyślnie proponuje Workers, dlatego Pages jest niżej.
3. Wybierz **GitHub**, zaloguj się i daj dostęp tylko do repozytorium `DockTray`.
4. Zaznacz repozytorium, kliknij **Begin setup** i wpisz:

   | Pole | Wartość |
   | --- | --- |
   | Project name | `docktray` |
   | Production branch | `main` |
   | Framework preset | None |
   | Build command | `exit 0` |
   | Build output directory | `site` |

5. Kliknij **Save and Deploy**. Strona pojawi się pod adresem `https://docktray.pages.dev`.
6. W projekcie otwórz **Settings → Build → Build watch paths** i w polu Include wpisz `site/*`. Cloudflare będzie wtedy publikować tylko zmiany strony.

Od tej pory każda zmiana w `site/` na `main` publikuje się sama. Limit darmowego planu to 500 publikacji miesięcznie.

### Inny adres

Jeśli nazwa `docktray` jest zajęta albo podłączasz własną domenę, zamień `https://docktray.pages.dev` na nowy adres w plikach `index.html`, `pl/index.html`, `robots.txt` i `sitemap.xml` w folderze `site/`. Bez tego strona działa, ale wyszukiwarki i podgląd linków dostaną zły adres.

Własną domenę dodasz w projekcie: **Custom domains → Set up a custom domain**. Samo podłączenie jest darmowe, płacisz tylko za domenę.

## Żeby stronę było widać

- W repozytorium na GitHubie kliknij koło zębate przy **About**. Wpisz adres strony, krótki opis i tematy: `docker`, `docker-compose`, `windows`, `system-tray`, `winui3`, `avalonia`, `dotnet`.
- W [Google Search Console](https://search.google.com/search-console) dodaj adres strony i zgłoś `sitemap.xml`.

## Czy instalatory mogą leżeć na Cloudflare?

Instalator Windows ma 40 MB, a Cloudflare Pages przyjmuje pliki do 25 MB. Zmieściłby się w Cloudflare R2 (10 GB za darmo, bez opłat za pobieranie), ale każde wydanie trzeba by wysyłać w dwa miejsca. GitHub Releases też jest darmowy, a przycisk na stronie od razu zaczyna pobieranie, więc R2 nic tu nie daje.
