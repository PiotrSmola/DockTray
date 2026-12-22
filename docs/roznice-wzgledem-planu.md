# Różnice względem planu

Plan jest w [PLAN.md](PLAN.md), makiety w [design](design). Świadome odstępstwa:

- **Folder ustawień** to `DockTray.Data`, nie `DockTray`. W tym drugim Velopack instaluje program i kasuje go przy odinstalowaniu, razem z ustawieniami.
- **Teksty** są w klasach C#, a nie w `.resw`, bo korzysta z nich też wersja macOS/Linux, a brak tłumaczenia jest błędem kompilacji.
- **Powiadomienia** idą przez ikonę w zasobniku (`Shell_NotifyIcon`), a jedna instancja opiera się na mutexie. `AppNotificationManager` i `AppInstance` dokładałyby biblioteki tylko dla tych dwóch rzeczy.
- **Kody 130, 137 i 143** nie są awarią: tak kończy się kontener zatrzymany z zewnątrz. Zakończone jednorazowe zadania Compose nie robią z projektu „częściowo działającego”.
- **Chip portu** zwykle znika po zatrzymaniu kontenera, bo Docker nie podaje wtedy portów na liście.
- **macOS i Linux** nie podają położenia ikony, więc okno otwiera się w rogu ekranu przy panelu. Na macOS kliknięcie ikony zawsze otwiera menu z pozycją „Otwórz DockTray”.
