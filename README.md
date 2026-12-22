# DockTray

Natywna aplikacja w zasobniku systemowym, która włącza i wyłącza kontenery Dockera i całe projekty Compose jednym kliknięciem. Bez otwierania Docker Desktop.

<p>
  <img src="docs/images/lista-ciemna.png" width="360" alt="Lista kontenerów w ciemnym motywie">
  <img src="docs/images/ustawienia-jasne.png" width="360" alt="Ustawienia w jasnym motywie">
</p>

## Co potrafi

- Przełącznik dla każdego kontenera i dla całego projektu Compose. Projekt startuje w kolejności z `depends_on`.
- Uruchamia i zatrzymuje silnik Docker Desktop. Kontener kliknięty przy wyłączonym silniku czeka w kolejce i rusza, gdy Docker odpowie.
- Restart, logi w terminalu, strona kontenera w przeglądarce, kopiowanie ID, przypinanie i ukrywanie.
- Ikona pokazuje stan: działa, startuje, problem, silnik wyłączony. Po nieoczekiwanym zakończeniu kontenera przychodzi powiadomienie.
- Skrót globalny `Win+Shift+D` (tylko Windows), pełna obsługa klawiaturą, motyw jasny i ciemny, język polski i angielski.

## Instalacja

Pliki są w [najnowszym wydaniu](https://github.com/PiotrSmola/DockTray/releases/latest).

| System | Plik |
| --- | --- |
| Windows 11 x64 | `DockTray-win-Setup.exe` |
| Windows 11 ARM64 | `DockTray-win-arm64-Setup.exe` |
| macOS 12+ (Apple Silicon) | `DockTray-osx-Setup.pkg` |
| Linux x64 | `DockTray.AppImage` |

Instalatory nie są podpisane:

- **Windows** pokaże ostrzeżenie SmartScreen: „Więcej informacji”, a potem „Uruchom mimo to”. Instalacja jest na konto użytkownika, bez uprawnień administratora.
- **macOS** zablokuje pakiet przy pierwszym otwarciu: Ustawienia systemowe → Prywatność i ochrona → „Otwórz mimo to”.
- **Linux**: nadaj plikowi prawo wykonywania (`chmod +x DockTray.AppImage`). GNOME potrzebuje rozszerzenia AppIndicator, żeby pokazać ikonę.

Zainstalowana aplikacja sprawdza nowe wersje 30 s po starcie i potem raz dziennie. Pobraną wersję instaluje przycisk „Uruchom ponownie” albo następny start programu.

Ustawienia i logi leżą w `%LOCALAPPDATA%\DockTray.Data` (Windows), `~/Library/Application Support/DockTray.Data` (macOS) i `~/.local/share/DockTray.Data` (Linux). Odinstalowanie ich nie usuwa.

## Pomiary

Windows, wersja wydaniowa x64 na maszynie GitHub Actions:

| Metryka | Cel | Wynik |
| --- | --- | --- |
| Procesor i zapytania do Dockera w spoczynku | 0 | 0 |
| Pamięć w tle przed pierwszym otwarciem okna | 40 MB | 15 MB |
| Pamięć w tle 5,5 min po zamknięciu okna | 40 MB | 50 MB, cel niespełniony |
| Pamięć z otwartym oknem, 30 kontenerów | 80 MB | 53 MB |
| Otwarcie gotowego okna (mediana) | 100 ms | 21 ms |
| Otwarcie okna tworzonego od nowa | 300 ms | 128–246 ms |
| Rozmiar na dysku | | 70 MB |

Metodę, wykresy, wyniki dla Linuksa i ograniczenia opisuje [raport](docs/raport-zasobow.md).

## Budowanie

Potrzebny jest .NET SDK 10 (dokładna wersja w `global.json`), a na Windows także narzędzia C++ z Visual Studio.

```bash
dotnet test --project tests/DockTray.Core.Tests -- --filter-not-trait "Category=Docker"
```

```bash
dotnet publish src/DockTray.App -c Release -r win-x64 -p:Platform=x64
```

```bash
dotnet run --project src/DockTray.Desktop
```

Instalator tworzy `packaging/pack.ps1` (wymaga `dotnet tool install -g vpk --version 1.2.161`).

| Katalog | Zawartość |
| --- | --- |
| `src/DockTray.Core` | klient Docker API, stan kontenerów, sterowanie silnikiem, ustawienia |
| `src/DockTray.Presentation` | ViewModele, teksty i aktualizacje, wspólne dla wszystkich systemów |
| `src/DockTray.App` | aplikacja Windows: WinUI 3, Native AOT |
| `src/DockTray.Desktop` | aplikacja macOS i Linux: Avalonia, Native AOT |
| `tests/DockTray.Core.Tests` | testy logiki na fałszywym serwerze Dockera |
| `tests/DockTray.UiTests` | testy na pulpicie Windows prawdziwą myszą i klawiaturą, w tym instalator |
| `site` | strona produktu |

Zmienne pomocne przy testowaniu: `DOCKER_HOST` (inny silnik), `DOCKTRAY_DATA_DIR` (inny folder ustawień), `DOCKTRAY_LOG=debug`, `DOCKTRAY_UPDATE_SOURCE` (folder z paczkami zamiast GitHuba).

### CI i wydania

- **CI** działa na pull requestach, które zmieniają coś więcej niż dokumentację i stronę: testy na Linuksie z prawdziwym Dockerem, build AOT, klikanie aplikacji i pełna ścieżka instalatora na Windows. Instalator i zrzuty ekranu są w artefaktach przebiegu.
- **Wydanie**: tag `vX.Y.Z` buduje wszystkie instalatory, publikuje je w GitHub Releases i aktualizuje `site/version.json`. Uruchomione ręcznie buduje same instalatory, bez publikacji.
- **Pomiary**: ręczny workflow, który mierzy pamięć, procesor i czas otwarcia.

Strona nie wymaga budowania. W Cloudflare Pages wystarczy podłączyć repozytorium z katalogiem wyjściowym `site` i pustym poleceniem budowania.

## Różnice względem planu

Plan jest w [docs/PLAN.md](docs/PLAN.md), makiety w [docs/design](docs/design). Świadome odstępstwa:

- **Folder ustawień** to `DockTray.Data`, nie `DockTray`. W tym drugim Velopack instaluje program i kasuje go przy odinstalowaniu, razem z ustawieniami.
- **Teksty** są w klasach C#, a nie w `.resw`, bo korzysta z nich też wersja macOS/Linux, a brak tłumaczenia jest błędem kompilacji.
- **Powiadomienia** idą przez ikonę w zasobniku (`Shell_NotifyIcon`), a jedna instancja opiera się na mutexie. `AppNotificationManager` i `AppInstance` dokładałyby biblioteki tylko dla tych dwóch rzeczy.
- **Kody 130, 137 i 143** nie są awarią: tak kończy się kontener zatrzymany z zewnątrz. Zakończone jednorazowe zadania Compose nie robią z projektu „częściowo działającego”.
- **Chip portu** zwykle znika po zatrzymaniu kontenera, bo Docker nie podaje wtedy portów na liście.
- **macOS i Linux** nie podają położenia ikony, więc okno otwiera się w rogu ekranu przy panelu. Na macOS kliknięcie ikony zawsze otwiera menu z pozycją „Otwórz DockTray”.
