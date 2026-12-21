# DockTray – plan implementacji

Dec 14, 2026 · @DreamTeamUR

## Cel i zakres

DockTray to natywna aplikacja w zasobniku systemowym Windows 11, która w dwóch kliknięciach włącza i wyłącza kontenery Dockera bez otwierania Docker Desktop i bez wpisywania komend. Ma wyglądać jak systemowe flyouty Windows 11 (głośność, Wi-Fi), a w spoczynku nie zużywać CPU.

**Zakres MVP**

- Ikona w trayu, której kolor pokazuje stan: silnik wyłączony, nic nie działa, część działa, wszystko działa, błąd.
- Flyout po lewym kliknięciu: lista kontenerów z przełącznikiem start/stop, pogrupowana po projektach Docker Compose.
- Przełączanie całego projektu Compose jednym przełącznikiem.
- Uruchamianie Docker Desktop w tle, gdy silnik nie działa, oraz zatrzymanie Dockera i WSL, żeby zwolnić RAM.
- Przypinanie ulubionych kontenerów, autostart z Windows, globalny skrót klawiszowy. Instalator bez UAC z automatycznymi aktualizacjami i strona do pobrania.

**Poza zakresem**

- Zarządzanie obrazami, wolumenami, sieciami i budowanie obrazów (od tego jest Docker Desktop i CLI).
- Tworzenie nowych kontenerów (`docker run`) i edycja plików Compose.
- Kontenery Windows (Windows containers) i zdalne hosty Dockera (w MVP tylko lokalny silnik).
- Kubernetes.

## Stos technologiczny

C# na .NET 10 (LTS) + WinUI 3 z Windows App SDK, publikowane jako Native AOT, bez instalatora runtime'u. Każda zależność musi być zgodna z AOT i trimmingiem — to kryterium odrzuca biblioteki oparte na refleksji.

| Element | Wybór | Dlaczego |
| --- | --- | --- |
| Runtime | .NET 10, `PublishAot=true` | Start bez JIT, jedna binarka, mniejszy RAM |
| UI | WinUI 3, najnowszy stabilny Windows App SDK (min. 1.6 — od tej wersji jest wsparcie AOT) | Mica/Acrylic, Fluent, wygląd jak flyouty systemowe |
| Tryb wdrożenia | Unpackaged, `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true` | Działa z ZIP-a, bez MSIX i bez instalowania Windows App Runtime |
| Ikona w trayu | Własna klasa na `Shell_NotifyIcon` przez Microsoft.Windows.CsWin32 | Generowane P/Invoke są zgodne z AOT; pełna kontrola nad pozycją ikony i komunikatami |
| MVVM | CommunityToolkit.Mvvm (source generators) | `[ObservableProperty]`, `[RelayCommand]` bez refleksji |
| JSON | System.Text.Json z `JsonSerializerContext` (source gen) | Jedyna droga do serializacji pod AOT |
| Docker API | Własny mini-klient: `HttpClient` + `SocketsHttpHandler.ConnectCallback` na `NamedPipeClientStream` | Docker.DotNet nie ma gwarancji zgodności z AOT, a potrzebujemy ok. 8 endpointów |
| Logowanie | `Microsoft.Extensions.Logging` + własny prosty provider do pliku | Diagnostyka bez ciężkich frameworków |
| Testy | xUnit + własny fałszywy serwer Docker API | Testy logiki bez prawdziwego Dockera |

Nie używamy: Docker.DotNet, Newtonsoft.Json, H.NotifyIcon (do sprawdzenia zgodności z AOT — jeśli działa bez ostrzeżeń trimmera, można go wziąć zamiast własnej klasy), żadnych kontenerów DI opartych na refleksji. Zależności wstrzykujemy ręcznie w `App.xaml.cs`.

Instalator i automatyczne aktualizacje: [Velopack](https://docs.velopack.io/) (NuGet `Velopack` + narzędzie `vpk`) — szczegóły w sekcji „Instalator, aktualizacje i dystrybucja”.

## Architektura i struktura projektu

Cała logika żyje w bibliotece `DockTray.Core` bez zależności od WinUI. Aplikacja `DockTray.App` to tylko cienka warstwa: ikona, okno i widoki. Dzięki temu logikę testujemy bez UI, a jedynym źródłem prawdy o kontenerach jest `ContainerStore`.

*Diagram: Stan płynie z jednego strumienia zdarzeń, UI tylko go wyświetla (architektura · 3 warstwy, 8 komponentów)*

Warstwa UI · DockTray.App\
Logika · DockTray.Core\
System · Docker, WSL\
FlyoutWindow · lista, przełączniki, · grupy Compose\
TrayIcon · Shell\_NotifyIcon; · kolor = stan Dockera\
Menu kontekstowe · natywne, otwiera się · od razu\
DockerApiClient · HTTP po named pipe, · strumień /events\
ContainerStore · jedyne źródło prawdy, · niemutowalna migawka\
EngineController · start Docker Desktop, · zwolnienie RAM\
Docker Engine API · \\\\.\\pipe\\docker\_engine\
Docker Desktop CLI · i wsl.exe\
start / stop\
zmiana stanu\
stan ikony\
uruchom, zatrzymaj\
REST + /events\
start, stop, --shutdown

Docker wysyła zdarzenia przez named pipe do `DockerApiClient`, `ContainerStore` składa z nich migawkę, a flyout i ikona tylko ją wyświetlają. Akcje użytkownika wracają do Dockera przez ten sam klient.

```
DockTray.sln
├─ src/
│  ├─ DockTray.Core/                 # net10.0, IsAotCompatible=true, zero WinUI
│  │  ├─ Docker/
│  │  │  ├─ DockerApiClient.cs       # HTTP po named pipe, wersjonowanie API
│  │  │  ├─ DockerEventStream.cs     # /events, reconnect z backoffem
│  │  │  ├─ Dtos.cs                  # rekordy odpowiedzi API
│  │  │  └─ DockerJsonContext.cs     # JsonSerializerContext (source gen)
│  │  ├─ State/
│  │  │  ├─ ContainerStore.cs        # stan + zdarzenie Changed
│  │  │  ├─ ComposeGrouper.cs        # grupowanie po etykietach Compose
│  │  │  └─ AggregateStatus.cs       # stan dla koloru ikony
│  │  ├─ Engine/
│  │  │  └─ EngineController.cs      # start/stop Docker Desktop, wsl --shutdown
│  │  └─ Settings/
│  │     ├─ AppSettings.cs
│  │     └─ SettingsStore.cs         # %LOCALAPPDATA%\DockTray\settings.json
│  └─ DockTray.App/                  # net10.0-windows10.0.22621.0, WinUI 3, PublishAot
│     ├─ App.xaml(.cs)               # kompozycja zależności, single instance
│     ├─ Tray/
│     │  ├─ TrayIcon.cs              # Shell_NotifyIcon, TaskbarCreated, pozycja ikony
│     │  └─ TrayIconRenderer.cs      # warianty ikon pod stan i motyw paska
│     ├─ Flyout/
│     │  ├─ FlyoutWindow.xaml(.cs)   # okno bez ramki, Acrylic, pozycjonowanie
│     │  ├─ FlyoutViewModel.cs
│     │  ├─ ContainerRowViewModel.cs
│     │  └─ ComposeGroupViewModel.cs
│     ├─ Settings/SettingsPage.xaml  # strona ustawień wewnątrz flyoutu
│     ├─ Interop/                    # NativeMethods.txt dla CsWin32, hotkey
│     ├─ Assets/                     # ikony .ico (stany × jasny/ciemny pasek)
│     └─ Strings/pl-PL, en-US/       # Resources.resw
└─ tests/
   └─ DockTray.Core.Tests/           # xUnit, fałszywy serwer Docker API
```

## Klient Docker Engine API

Aplikacja rozmawia bezpośrednio z Docker Engine API przez named pipe `\\.\pipe\docker_engine`, bez wywoływania `docker.exe`. Jeden `HttpClient` żyje przez cały czas działania aplikacji.

**Połączenie**

- `SocketsHttpHandler` z `ConnectCallback`, który otwiera `NamedPipeClientStream(".", "docker_engine", PipeDirection.InOut, PipeOptions.Asynchronous)` i zwraca strumień. `BaseAddress = http://docker/`.
- Jeśli ustawiona jest zmienna `DOCKER_HOST` w formacie `npipe:////./pipe/<nazwa>`, użyj tej nazwy pipe'a. Inne schematy (`tcp://`, `ssh://`) są poza MVP — pokaż komunikat w ustawieniach.
- Przy starcie: `GET /_ping`, potem `GET /version` i odczyt `ApiVersion`. Wszystkie dalsze ścieżki mają prefiks `/v{ApiVersion}/`. Minimalna obsługiwana wersja API: 1.41 (niższa = komunikat "zaktualizuj Dockera").
- Timeout zwykłych żądań: 10 s. Strumień zdarzeń bez timeoutu, z `CancellationToken`.

**Endpointy w MVP**

| Metoda i ścieżka | Do czego |
| --- | --- |
| `GET /_ping` | Czy silnik żyje |
| `GET /version` | Wersja API i silnika |
| `GET /containers/json?all=true` | Pełna lista kontenerów (stan, etykiety, porty, obraz) |
| `GET /containers/{id}/json` | Szczegóły jednego kontenera po zdarzeniu (health, exit code) |
| `POST /containers/{id}/start` | Start (204 = OK, 304 = już działa — oba traktuj jako sukces) |
| `POST /containers/{id}/stop?t=10` | Stop z łagodnym czasem 10 s (304 = już zatrzymany) |
| `POST /containers/{id}/restart?t=10` | Restart z menu kontekstowego |
| `GET /events?filters={"type":["container"]}&since=<unix>` | Strumień zdarzeń, jeden JSON na linię |

**Zasady implementacji**

- DTO jako `record` z `[JsonPropertyName]`, tylko pola, których używamy. Wszystkie typy zarejestrowane w `DockerJsonContext`.
- Strumień `/events` czytany przez `StreamReader.ReadLineAsync` i deserializowany linia po linii. Po zerwaniu: ponowne połączenie z backoffem 1 s, 2 s, 5 s, 10 s (maks.), a po połączeniu pełne `GET /containers/json`, żeby nadrobić lukę.
- Błędy API mapowane na jeden typ `DockerApiException(StatusCode, Message)` z treścią `message` z odpowiedzi Dockera.
- Brak pipe'a (`FileNotFoundException`/`TimeoutException` przy łączeniu) = stan `EngineOffline`, nie wyjątek do UI.
- `UnauthorizedAccessException` przy pipe = stan `AccessDenied` z podpowiedzią o grupie `docker-users`.

## Model stanu i zdarzenia

`ContainerStore` trzyma niemutowalną migawkę stanu i podmienia ją w całości przy każdej zmianie. UI subskrybuje jedno zdarzenie `Changed` i nigdy nie pyta Dockera samo. Nie ma żadnego timera ani pollingu.

**Typy**

```csharp
enum EngineState { Unknown, Offline, Starting, Online, AccessDenied, Unsupported }
enum RunState { Running, Paused, Restarting, Exited, Created, Dead }
enum PendingOp { None, Starting, Stopping, Restarting }

record ContainerInfo(
    string Id, string Name, string Image, RunState State, string Status,
    string? Health, IReadOnlyList<PortBinding> Ports,
    string? ComposeProject, string? ComposeService, string? ComposeWorkingDir,
    IReadOnlyList<string> DependsOn, PendingOp Pending);

record StoreSnapshot(EngineState Engine, ImmutableArray<ContainerInfo> Containers,
    AggregateStatus Aggregate, DateTimeOffset Updated);
```

**Przepływ**

1. Start: `/_ping` → przy sukcesie zapamiętaj czas `t0`, pobierz `GET /containers/json?all=true`, zbuduj migawkę.
2. Subskrybuj `/events` od `since=t0`, żeby nie zgubić zdarzeń między listą a subskrypcją.
3. Zdarzenia `start`, `die`, `stop`, `pause`, `unpause`, `restart`, `health_status`, `rename` → dołóż ID do kolejki, odczekaj 150 ms (debounce — `docker compose up` wysyła serię zdarzeń), potem `GET /containers/{id}/json` dla każdego ID z kolejki i podmień wpisy.
4. `create` i `destroy` → pełne przeładowanie listy (też po debounce).
5. Zerwanie strumienia → `EngineState.Offline` po 2 nieudanych próbach, ping co 10 s tylko w tym stanie (jedyny wyjątek od "bez pollingu").
6. Każda zmiana migawki publikowana na wątek UI przez `DispatcherQueue.TryEnqueue` w warstwie App, nie w Core.

**Grupowanie Compose**

- Klucz grupy: etykieta `com.docker.compose.project`. Nazwa usługi: `com.docker.compose.service`. Folder projektu: `com.docker.compose.project.working_dir` (pokazywany jako podpis grupy).
- Kolejność startu projektu: z etykiety `com.docker.compose.depends_on`, jeśli istnieje (format `service:condition:restart,...`); sortowanie topologiczne, a bez etykiety — wszystkie naraz.
- Stop projektu: wszystkie kontenery równolegle (`Task.WhenAll`), bo Docker i tak czeka na `t=10`.
- Stan grupy: `Running` gdy wszystkie działają, `Partial` gdy część, `Stopped` gdy żaden. Przełącznik grupy w stanie `Partial` pokazuje stan pośredni, a kliknięcie uruchamia brakujące.
- Kontenery bez etykiety Compose trafiają do sekcji "Pojedyncze kontenery".

**AggregateStatus dla ikony**

`EngineOff` (silnik nie działa) · `Idle` (silnik działa, 0 uruchomionych) · `Partial` (któryś projekt Compose działa tylko częściowo) · `Running` (coś działa, nic nie jest w połowie) · `Problem` (kontener `unhealthy` albo zakończony z kodem ≠ 0 w ciągu ostatnich 10 minut).

## Ikona w trayu i flyout

Lewe kliknięcie ikony otwiera własne okno-flyout przyklejone do paska zadań, prawe — małe natywne menu kontekstowe. Flyout ma wyglądać i zachowywać się jak systemowe flyouty Windows 11: Acrylic, zaokrąglone rogi, wjazd od dołu, zamknięcie po kliknięciu obok.

**Ikona (`TrayIcon`)**

- `Shell_NotifyIcon` z `NIM_ADD` / `NIM_MODIFY`, `NOTIFYICON_VERSION_4`, stały GUID ikony (Windows zapamiętuje wtedy, czy użytkownik przypiął ją na pasku).
- Ukryte okno komunikatów (message-only window) odbiera `WM_LBUTTONUP`, `WM_RBUTTONUP`/`WM_CONTEXTMENU` i `NIN_KEYSELECT` (obsługa z klawiatury).
- Rejestracja `RegisterWindowMessage("TaskbarCreated")` — po restarcie Explorera ikona dodawana ponownie.
- Tooltip: `Docker: 3 z 7 działa` albo `Docker nie działa`.
- 5 stanów × 2 motywy paska (jasny/ciemny) = 10 plików `.ico` (16, 20, 24, 32 px). Motyw z `HKCU\...\Themes\Personalize\SystemUsesLightTheme`, odświeżany po `WM_SETTINGCHANGE`.
- Wygląd ikony: monochromatyczny wieloryb/kontener w stylu Segoe Fluent + mała kropka statusu w prawym dolnym rogu (zielona, żółta, czerwona; brak kropki = bezczynny; przygaszona ikona = silnik wyłączony).
- Menu kontekstowe (natywne `TrackPopupMenuEx`, bez WinUI — otwiera się natychmiast): Otwórz · Uruchom/Zatrzymaj Docker · Otwórz Docker Desktop · Ustawienia · Zakończ.

**Okno flyoutu (`FlyoutWindow`)**

- `AppWindow` z `OverlappedPresenter`: bez paska tytułu i ramki, `IsResizable=false`, `IsAlwaysOnTop=true`, ukryte z paska zadań i Alt+Tab (`IsShownInSwitchers=false`).
- Tło `DesktopAcrylicBackdrop`, rogi przez `DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND)`.
- Szerokość 360 px (skalowana DPI), wysokość dopasowana do treści, maks. 70% wysokości obszaru roboczego, potem przewijanie.
- Pozycja: prostokąt ikony z `Shell_NotifyIconGetRect`, krawędź paska z `SHAppBarMessage(ABM_GETTASKBARPOS)`; okno wyrównane do prawej krawędzi obszaru roboczego monitora, na którym jest ikona, 12 px odstępu. Obsłużyć pasek u góry, po lewej i po prawej.
- Animacja: wjazd 16 px od strony paska + fade, ok. 150 ms (Composition API). Zamykanie bez animacji (jak w systemie).
- Zamykanie: utrata aktywacji (`Activated` z `Deactivated`), Esc, ponowne kliknięcie ikony.

**Zawartość flyoutu (od góry)**

1. Nagłówek: „Docker”, status silnika (kropka + tekst, np. „Działa · 3 z 7”), przycisk „…” (Docker Desktop, zatrzymaj silnik, zwolnij RAM).
2. Pole wyszukiwania — widoczne tylko przy więcej niż 8 kontenerach; filtruje po nazwie, obrazie i projekcie.
3. Sekcja „Przypięte”.
4. Projekty Compose: wiersz grupy (nazwa, folder, licznik „2/3”, przełącznik całego projektu, strzałka rozwijania), pod nim kontenery z wcięciem. Rozwinięcie zapamiętywane w ustawieniach.
5. Sekcja „Pojedyncze kontenery”.
6. Stopka: „Otwórz Docker Desktop”, ikona ustawień.

**Wiersz kontenera**

- Kropka stanu · nazwa (półgruba) · pod nią obraz:tag i czas działania (`Status` z API, np. „Up 2 hours”) drugorzędnym kolorem · chipy portów `8080→80` · `ToggleSwitch` po prawej.
- Przełącznik: optymistycznie zmienia stan, pokazuje `ProgressRing` zamiast suwaka do potwierdzenia przez zdarzenie; brak potwierdzenia w 30 s → powrót i `InfoBar` z błędem.
- Najechanie: przyciski Restart, Otwórz w przeglądarce (pierwszy port HTTP → `http://localhost:<port>`), Logi (`wt.exe docker logs -f <nazwa>`, a bez Windows Terminal `cmd /k`).
- Menu kontekstowe wiersza: Przypnij/Odepnij, Ukryj, Kopiuj ID, Kopiuj nazwę, Otwórz folder projektu.
- `unhealthy` → czerwona kropka i podpis; zakończony z kodem ≠ 0 → podpis „Zakończony (kod 1)”.

**Puste i specjalne stany**

- Silnik wyłączony: ilustracja + „Docker nie działa” + przycisk „Uruchom Docker”.
- Silnik startuje: pasek postępu nieokreślonego + „Uruchamianie Dockera…”.
- Brak kontenerów: „Brak kontenerów” + jedno zdanie o `docker run`.
- Brak dostępu do pipe'a: `InfoBar` o grupie `docker-users`.

**Klawiatura i dostępność**

Strzałki poruszają się po wierszach, Spacja przełącza, Enter rozwija grupę, Ctrl+F przenosi do wyszukiwania. Każdy przełącznik ma `AutomationProperties.Name` w formie „Kontener api, działa”. Kolor nigdy nie jest jedynym nośnikiem stanu — zawsze jest też tekst.

## Cykl życia Docker Desktop i WSL

`EngineController` uruchamia Docker Desktop w tle, gdy silnik nie działa, i umie go zatrzymać razem z WSL. Wszystkie wywołania procesów idą przez `Process.Start` z `CreateNoWindow=true` i `UseShellExecute=false`, z timeoutem.

**Uruchomienie silnika**

1. Spróbuj `docker desktop start --detach` (CLI Docker Desktop; flagę `--detach` sprawdzić w `docker desktop start --help` na docelowej wersji i dobrać, jeśli się różni).
2. Gdy CLI nie istnieje albo zwróci błąd: uruchom `Docker Desktop.exe`. Ścieżkę odczytaj z rejestru `HKLM\SOFTWARE\Docker Inc.\Docker Desktop` (wartość `AppPath`), a domyślnie `C:\Program Files\Docker\Docker\Docker Desktop.exe`. Do sprawdzenia: czy w tym trybie otwiera się okno Dashboardu — jeśli tak, opisać to w README.
3. Stan `Starting` + ping co 2 s przez maks. 120 s. Sukces → normalny przepływ ze `ContainerStore`. Przekroczenie czasu → `InfoBar` „Docker nie uruchomił się w 2 minuty”.
4. Kliknięcie przełącznika kontenera przy wyłączonym silniku: akcja trafia do kolejki, silnik startuje, po `Online` kolejka się wykonuje.

**Zatrzymanie i zwolnienie RAM**

- „Zatrzymaj Docker” → `docker desktop stop`, fallback: zamknięcie procesu `Docker Desktop.exe` (`CloseMainWindow`, potem `Kill` po 15 s).
- „Zwolnij RAM” → zatrzymanie Dockera, potem `wsl --shutdown`. Przed wykonaniem okno potwierdzenia, bo wyłącza **wszystkie** dystrybucje WSL, nie tylko Dockera.
- Gdy działają kontenery, oba polecenia najpierw pytają: „Działa 3 kontenery. Zatrzymać je i wyłączyć Dockera?”.

**Wykrywanie instalacji**

Brak Docker Desktop (brak klucza rejestru i pliku) → stan `Unsupported`, flyout pokazuje link do strony instalacji i nic więcej. Zainstalowany Docker Engine w WSL bez Docker Desktop działa, jeśli wystawia pipe przez `DOCKER_HOST` — wtedy przyciski start/stop silnika są ukryte.

## Ustawienia, ulubione, autostart, skróty

Ustawienia to jeden plik `%LOCALAPPDATA%\DockTray\settings.json`, zapisywany atomowo (zapis do `.tmp`, potem `File.Replace`). Strona ustawień otwiera się wewnątrz flyoutu (nawigacja `Frame`), bez osobnego okna.

| Ustawienie | Domyślnie | Uwagi |
| --- | --- | --- |
| Uruchamiaj z Windows | wł. | Wpis `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, wartość `DockTray` = ścieżka launchera z katalogu instalacji (stała między aktualizacjami) + `--background` |
| Uruchamiaj Docker razem z DockTray | wył. | Przy starcie aplikacji `EngineController.Start()` |
| Pokazuj zatrzymane kontenery | wł. | Wył. = tylko działające i przypięte |
| Skrót otwierający flyout | Win+Shift+D | `RegisterHotKey` w oknie komunikatów; konflikt = komunikat w ustawieniach |
| Powiadomienie, gdy kontener padnie | wł. | Tylko `die` z kodem ≠ 0 bez wcześniejszego `stop` od użytkownika; `AppNotificationManager` |
| Czas zatrzymania (`t`) | 10 s | Przekazywany do `/stop` i `/restart` |
| Język | systemowy | pl-PL lub en-US |

**Przypięte i ukryte**

- Klucz przypięcia to nie ID (zmienia się po `docker compose up --force-recreate`), tylko `projekt/usługa` dla Compose albo nazwa kontenera dla pojedynczych.
- Przypięte pokazują się w osobnej sekcji na górze, w kolejności przypinania. Ukryte nie pokazują się nigdzie, a w ustawieniach jest lista z przyciskiem „Pokaż”.
- Stan rozwinięcia grup Compose też zapisywany po nazwie projektu.

**Jedna instancja**

`AppInstance.FindOrRegisterForKey("DockTray")`; druga instancja przekierowuje aktywację do pierwszej (która otwiera flyout) i kończy działanie.

## Wydajność i budżet pamięci

W spoczynku aplikacja ma zużywać 0% CPU i budzić się tylko na zdarzenia z Dockera albo kliknięcie. Poniższe liczby to cele do zmierzenia w milestone 10, nie gwarancje — jeśli WinUI ich nie dowiezie, zapisujemy faktyczne wyniki i decydujemy, co ciąć.

| Metryka | Cel | Jak mierzyć |
| --- | --- | --- |
| CPU w spoczynku | 0% przez 10 min, brak wybudzeń poza zdarzeniami | Menedżer zadań, `wpr`/WPA |
| Pamięć prywatna w spoczynku (flyout nieotwierany od 5 min) | do 40 MB | Process Explorer, kolumna Private Bytes |
| Pamięć z otwartym flyoutem, 30 kontenerów | do 80 MB | j.w. |
| Czas otwarcia flyoutu (ciepły) | do 100 ms od kliknięcia do pierwszej klatki | `Stopwatch` + log |
| Czas otwarcia flyoutu (zimny, po zwolnieniu okna) | do 300 ms | j.w. |
| Rozmiar katalogu po publikacji | jak najmniejszy, zmierzyć i zapisać | `dir /s` |

**Techniki**

- Zero timerów w stanie `Online`. Jedyny okresowy ping to stan `Offline` (co 10 s) i `Starting` (co 2 s).
- Okno flyoutu tworzone przy pierwszym otwarciu i trzymane ukryte; po 5 minutach bez otwarcia niszczone (`Close`), a `ContainerStore` zostaje. Następne otwarcie tworzy je od nowa.
- `ListView` z wirtualizacją (`ItemsStackPanel`) dla list powyżej 30 wierszy; `x:Bind` z `Mode=OneWay` zamiast `Binding` (kompilowane, bez refleksji).
- Aktualizacje kolekcji przez diff po ID (zmienione wiersze podmieniane w miejscu), nie `Clear()` + dodawanie — bez migotania i bez zbędnych alokacji.
- Ikony `.ico` ładowane raz (`LoadImage`) i trzymane jako `HICON`.
- `csproj`: `PublishAot=true`, `OptimizationPreference=Size`, `UseSystemResourceKeys=true`, `ConcurrentGarbageCollection=false`, `TieredPGO=true`. `InvariantGlobalization` zostaje wyłączone, bo potrzebujemy polskiego formatowania.
- Strumień `/events` w jednym `Task` z `ConfigureAwait(false)`; wątek UI dotykany tylko przy zmianie migawki.

## Błędy i przypadki brzegowe

Żaden błąd nie może zamknąć aplikacji ani zostawić przełącznika w fałszywym stanie. Każdy nieobsłużony wyjątek trafia do logu (`%LOCALAPPDATA%\DockTray\logs`, rotacja 5 × 1 MB), a użytkownik widzi `InfoBar`, nie okno błędu.

| Sytuacja | Zachowanie |
| --- | --- |
| Docker Desktop nie jest zainstalowany | Stan `Unsupported`, link do instalacji, ikona przygaszona |
| Silnik startuje (pipe jest, `/_ping` zwraca 500) | Stan `Starting`, ping co 2 s |
| Brak uprawnień do pipe'a | Stan `AccessDenied`, komunikat o grupie `docker-users` i wylogowaniu |
| Docker przełączony na Windows containers | `/version` zwraca `Os: windows` → komunikat „Tryb Windows containers nie jest obsługiwany” |
| Za stara wersja API (< 1.41) | Stan `Unsupported` z wersją w treści |
| `docker context` wskazuje zdalny host | Ignorujemy kontekst w MVP, łączymy się z lokalnym pipe'em; informacja w ustawieniach |
| Docker Desktop restartuje się | Strumień zdarzeń się zrywa → reconnect z backoffem, po powrocie pełne przeładowanie |
| Uśpienie i wybudzenie komputera | `PowerManager` / `WM_POWERBROADCAST` (`PBT_APMRESUMEAUTOMATIC`) → wymuszony reconnect |
| Restart Explorera | Komunikat `TaskbarCreated` → ponowne `NIM_ADD` |
| Zmiana DPI lub monitora | Pozycja i rozmiar flyoutu liczone przy każdym otwarciu, nie cache'owane |
| Pasek zadań u góry / z boku / auto-ukrywany | Kierunek wjazdu i krawędź dopasowane do `ABM_GETTASKBARPOS` |
| Kontener usunięty, gdy flyout jest otwarty | Wiersz znika z animacją, bez wyjątku przy kliknięciu w nieistniejące ID (404 = odśwież listę) |
| Start kończy się błędem (np. zajęty port) | Przełącznik wraca, `InfoBar` z treścią `message` z API |
| Kontener z `restart: always` po stopie | Docker go nie wznawia po ręcznym `stop` — nic nie robimy, ale zdarzenia i tak aktualizują stan |
| Wiele szybkich kliknięć w jeden przełącznik | Przełącznik zablokowany, dopóki `Pending != None` |
| Ponad 100 kontenerów | Wirtualizacja listy, wyszukiwanie widoczne zawsze |

## Testy

Cała logika w `DockTray.Core` ma testy jednostkowe uruchamiane bez Dockera; UI sprawdzamy listą kontrolną ręcznie.

- **Fałszywy serwer Docker API**: w testach własny `NamedPipeServerStream` z unikalną nazwą pipe'a, prosty router HTTP/1.1 i skryptowane odpowiedzi oraz zdarzenia. Ten sam `DockerApiClient` co w produkcji, tylko inna nazwa pipe'a.
- **Testy jednostkowe**: grupowanie Compose (etykiety, brak etykiet, `depends_on` i sortowanie topologiczne, cykl = start bez kolejności), `AggregateStatus` dla wszystkich kombinacji, reduktor zdarzeń (start, die, destroy, seria z debounce), serializacja ustawień i migracja brakujących pól, parsowanie `DOCKER_HOST`.
- **Testy połączenia**: reconnect po zerwaniu strumienia, `since` bez gubienia zdarzeń, timeout, 304 na start/stop jako sukces, 404 po usunięciu kontenera.
- **Testy integracyjne (opcjonalne, `[Trait("Category","Docker")]`)**: prawdziwy Docker, kontener `alpine sleep infinity`, start/stop i oczekiwanie na zdarzenie. Uruchamiane lokalnie, nie w CI.
- **Sprawdzenie AOT w CI**: `dotnet publish` z `PublishAot=true` i `TreatWarningsAsErrors` dla ostrzeżeń IL2xxx/IL3xxx — każde ostrzeżenie trimmera blokuje build.
- **Lista kontrolna UI** (plik `docs/manual-test.md`): pasek na dole, u góry i z boku; skalowanie 100/150/200%; dwa monitory; motyw jasny i ciemny; restart Explorera; uśpienie i wybudzenie; obsługa samą klawiaturą; Narrator.

## Build, AOT, pakowanie, CI

Wynik buildu to samodzielny katalog (ZIP) dla x64 i ARM64, uruchamiany bez instalatora. Build ma najpierw działać jako AOT, a dopiero potem rosnąć — dlatego pusta aplikacja z AOT to milestone 1.

**Kluczowe właściwości `DockTray.App.csproj`**

```xml
<OutputType>WinExe</OutputType>
<TargetFramework>net10.0-windows10.0.22621.0</TargetFramework>
<TargetPlatformMinVersion>10.0.22000.0</TargetPlatformMinVersion>
<Platforms>x64;ARM64</Platforms>
<RuntimeIdentifiers>win-x64;win-arm64</RuntimeIdentifiers>
<UseWinUI>true</UseWinUI>
<WindowsPackageType>None</WindowsPackageType>
<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>
<PublishAot>true</PublishAot>
<OptimizationPreference>Size</OptimizationPreference>
<UseSystemResourceKeys>true</UseSystemResourceKeys>
<Nullable>enable</Nullable>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<ApplicationManifest>app.manifest</ApplicationManifest>  <!-- PerMonitorV2 DPI -->
```

**Publikacja**

```
dotnet publish src/DockTray.App -c Release -r win-x64
dotnet publish src/DockTray.App -c Release -r win-arm64
```

**CI (GitHub Actions, `windows-latest`)**

1. `dotnet restore` + `dotnet build` + `dotnet test tests/DockTray.Core.Tests --filter Category!=Docker`.
2. `dotnet publish` dla obu architektur — ostrzeżenia AOT/trim = błąd.
3. Zapisanie rozmiaru katalogu publikacji w podsumowaniu joba.
4. Na tagu `v*`: wydanie przez Velopack (sekcja niżej).

## Instalator, aktualizacje i dystrybucja

Instalator i automatyczne aktualizacje obsługuje Velopack. Pliki wydań leżą w GitHub Releases, a strona produktu na Cloudflare Pages (plan darmowy) tylko do nich linkuje. Binariów nie trzymamy na Pages, bo pojedynczy plik może tam mieć najwyżej 25 MiB ([limity Pages](https://developers.cloudflare.com/pages/platform/limits/)), a samodzielna aplikacja WinUI z instalatorem może tę granicę przekroczyć.

**Instalator (Velopack)**

- `vpk pack -u DockTray -v <wersja> -p <katalog publish>` tworzy z wyniku `dotnet publish`: instalator `Setup.exe`, paczkę portable, pełny pakiet aktualizacji i pakiet delta.
- Instalacja per-user w `%LOCALAPPDATA%`, bez uprawnień administratora i bez UAC. Velopack dodaje wpis w „Aplikacje i funkcje” i skrót w menu Start.
- W aplikacji: własna metoda `Main` (`DISABLE_XAML_GENERATED_MAIN` w csproj), której pierwsza linia to `VelopackApp.Build().Run()`, wywołana przed startem WinUI. Velopack uruchamia exe ze specjalnymi argumentami przy instalacji, aktualizacji i deinstalacji.
- Hooki: `OnFirstRun` → włącz autostart (domyślne ustawienie) i otwórz flyout; `OnBeforeUninstallFastCallback` → usuń wpis `HKCU\...\Run`. Folder ustawień zostaje (decyzja; do zmiany w ustawieniach).
- Zgodność z AOT: sprawdzić w milestone 11, czy biblioteka Velopack nie daje ostrzeżeń trimmera. Jeśli daje — opisać rozbieżność, nie wyciszać (zasada z promptu).

**Aktualizacje w aplikacji**

- `UpdateManager` ze źródłem GitHub (repozytorium projektu); sprawdzenie 30 s po starcie i raz na 24 h. To drugi i ostatni dozwolony timer — koszt pomijalny.
- Nowa wersja pobiera się w tle. W stopce flyoutu pojawia się „Dostępna wersja X.Y.Z · Uruchom ponownie”; klik → `ApplyUpdatesAndRestart`. Bez kliknięcia aktualizacja instaluje się przy następnym uruchomieniu.
- W ustawieniach: „Sprawdzaj aktualizacje automatycznie” (domyślnie wł.), przycisk „Sprawdź teraz”, przełącznik „Wersje beta” (pre-release z GitHuba).

**Wydanie (GitHub Actions, na tagu `v*`)**

Wzorzec z [dokumentacji Velopacka dla GitHub Actions](https://docs.velopack.io/distributing/github-actions): pobierz poprzednie wydanie → spakuj nowe → wyślij.

```yaml
permissions:
  contents: write
# ...po dotnet publish dla win-x64 do katalogu publish/x64
- run: |
    dotnet tool install -g vpk
    vpk download github --repoUrl https://github.com/${{ github.repository }}
    vpk pack -u DockTray -v $VERSION -p publish/x64
    vpk upload github --repoUrl https://github.com/${{ github.repository }} --publish --releaseName "DockTray $VERSION" --tag v$VERSION --token ${{ secrets.GITHUB_TOKEN }}
```

ARM64 jako osobny kanał Velopacka (`--channel win-arm64`) w tym samym wydaniu — dokładne flagi sprawdzić w `vpk pack -H` dla zainstalowanej wersji.

**Strona produktu na Cloudflare Pages**

- Folder `site/` w tym samym repo: statyczny HTML + CSS, bez frameworka (jedna strona). Projekt Pages podłączony do repo, katalog wyjściowy `site/`, deploy automatycznie z gałęzi `main`.
- Przycisk „Pobierz” prowadzi do `https://github.com/<user>/docktray/releases/latest/download/<plik instalatora>`. Nazwa pliku instalatora musi być stała, bez numeru wersji — sprawdzić, jaką nazwę nadaje `vpk`, i w razie potrzeby ustawić ją w CI.
- Numer aktualnej wersji: CI po wydaniu zapisuje `site/version.json` i commituje, co odpala deploy strony. Bez zapytań do API GitHuba z przeglądarki.
- Treść: hasło, zrzut flyoutu (z makiet), trzy cechy, wymagania (Windows 11, Docker Desktop), link do repo, krótka instrukcja dla ostrzeżenia SmartScreen.
- Adres: `<projekt>.pages.dev` za darmo; własna domena opcjonalnie.

**Podpis kodu i SmartScreen**

- Bez podpisu Windows SmartScreen pokazuje ostrzeżenie przy pierwszym uruchomieniu instalatora. W MVP wydajemy bez podpisu i opisujemy to na stronie i w README.
- Później: darmowy podpis dla projektów open source (np. SignPath Foundation — sprawdzić warunki) albo płatna usługa podpisu. `vpk pack` ma opcje podpisu, więc to zmiana tylko w CI.

**winget (po v0.1.0)**

Manifest w repozytorium `microsoft/winget-pkgs` generowany przez `wingetcreate` w CI po każdym wydaniu stabilnym.

## Kamienie milowe

Dwanaście kroków w kolejności — każdy kończy się działającym buildem AOT i commitem. Claude Code nie przechodzi do następnego, dopóki kryterium „Gotowe, gdy” nie jest spełnione.

| # | Zakres | Gotowe, gdy |
| --- | --- | --- |
| 1 | Szkielet solucji według struktury z tego planu, pusty projekt WinUI 3 unpackaged + AOT, CI | `dotnet publish -r win-x64` daje uruchamialny exe bez ostrzeżeń AOT; CI zielone |
| 2 | `DockerApiClient`: pipe, `/_ping`, `/version`, lista, start/stop/restart, DTO + `JsonSerializerContext` | Testy na fałszywym serwerze przechodzą; tymczasowy przycisk w oknie listuje prawdziwe kontenery |
| 3 | `DockerEventStream` + `ContainerStore` + `ComposeGrouper` + `AggregateStatus` | Testy reduktora i grupowania przechodzą; `docker run`/`docker stop` w terminalu zmienia stan w logu w < 1 s |
| 4 | `TrayIcon` (CsWin32), 10 wariantów ikony, tooltip, menu kontekstowe, `TaskbarCreated` | Ikona zmienia kolor zależnie od stanu; przetrwa restart Explorera; „Zakończ” zamyka aplikację |
| 5 | `FlyoutWindow`: brak ramki, Acrylic, rogi, pozycjonowanie, animacja, zamykanie | Flyout otwiera się przy ikonie na każdej krawędzi paska i przy 100/150/200% DPI; znika po kliknięciu obok |
| 6 | Lista kontenerów: wiersze, grupy Compose, przełączniki z `Pending`, akcje przy najechaniu, puste stany | Start/stop pojedynczych kontenerów i całych projektów działa; błędy pokazują się w `InfoBar` |
| 7 | `EngineController`: start Docker Desktop w tle, kolejka akcji, stop, „Zwolnij RAM” | Z wyłączonym Dockerem kliknięcie kontenera uruchamia silnik, a potem kontener |
| 8 | Ustawienia, przypięte/ukryte, autostart, skrót, powiadomienia, jedna instancja | Ustawienia przetrwają restart; Win+Shift+D otwiera flyout; druga instancja aktywuje pierwszą |
| 9 | Dopracowanie: klawiatura, Narrator, tłumaczenia pl/en, przypadki brzegowe z tabeli | Cała lista kontrolna z `docs/manual-test.md` odhaczona |
| 10 | Pomiary z sekcji „Wydajność”, poprawki, README | Wyniki pomiarów zapisane w README |
| 11 | Velopack: własny `Main`, hooki, `UpdateManager`, UI aktualizacji, workflow wydania na tagu | Tag `v0.1.0` tworzy release z instalatorem x64 i ARM64; instalacja bez UAC; `v0.1.1` aktualizuje zainstalowaną `v0.1.0` po restarcie |
| 12 | Strona w `site/` na Cloudflare Pages, `version.json` z CI, sekcja o SmartScreen | Strona pod `*.pages.dev` pobiera aktualny instalator jednym kliknięciem |

## Prompt startowy dla Claude Code

Zapisz ten dokument w repo jako `docs/PLAN.md` (eksport do Markdown), a w Claude Code wklej poniższy prompt. Każdy kolejny milestone zaczynaj od nowej rozmowy z tym samym promptem i numerem milestone'u.

```markdown
Budujemy DockTray — natywną aplikację w zasobniku Windows 11 do włączania i wyłączania kontenerów Dockera.
Pełny plan jest w docs/PLAN.md. Przeczytaj go cały, zanim cokolwiek napiszesz.

Twarde zasady:
- C# / .NET 10, WinUI 3 (Windows App SDK), unpackaged, self-contained, Native AOT.
- Każda zależność musi być zgodna z AOT i trimmingiem. Zero refleksji, zero Newtonsoft, zero Docker.DotNet.
- JSON tylko przez System.Text.Json z JsonSerializerContext. MVVM przez CommunityToolkit.Mvvm. P/Invoke przez CsWin32.
- Ostrzeżenia IL2xxx/IL3xxx są błędami. Nie wyłączaj ich i nie tłum bez mojej zgody.
- Żadnego pollingu w stanie Online — stan aktualizuje tylko strumień /events.
- Logika w DockTray.Core (bez WinUI), testowana xUnit na fałszywym serwerze Docker API.

Teraz realizujesz tylko milestone {N} z sekcji "Kamienie milowe".
1. Wypisz plan kroków dla tego milestone'u i pliki, które zmienisz.
2. Zaimplementuj, uruchom testy i dotnet publish -c Release -r win-x64.
3. Sprawdź kryterium "Gotowe, gdy". Jeśli czegoś nie da się sprawdzić automatycznie, napisz mi dokładnie, co mam kliknąć i co powinienem zobaczyć.
4. Jeśli plan w docs/PLAN.md okazał się błędny (np. API zachowuje się inaczej), zatrzymaj się i opisz rozbieżność, zamiast improwizować.
5. Na koniec: krótkie podsumowanie i propozycja wiadomości commita.
```

Makiety flyoutu i ikony są w osobnym projekcie Claude Design — dołóż zrzuty ekranu do `docs/design/` i wskaż je w milestone 4–8 (tray, flyout, stany, ustawienia) i 12 (strona produktu).
