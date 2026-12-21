# Lista kontrolna UI

✅ sprawdza CI przy każdym pull requeście (Windows Server 2025, `tests/DockTray.UiTests`).
☐ wymaga prawdziwego komputera z Windows 11. Przejdź przed wydaniem.

## Zasobnik i okno

- ✅ Lewy klik ikony otwiera okno, drugi klik je zamyka.
- ✅ Prawy klik pokazuje menu; „Zakończ” zamyka program.
- ✅ Klik poza oknem i Esc zamykają okno.
- ✅ `Win+Shift+D` otwiera i zamyka okno, także po zmianie skrótu w ustawieniach.
- ✅ Druga instancja otwiera okno pierwszej i kończy się.
- ✅ Po restarcie Explorera ikona wraca.
- ☐ Pasek zadań u góry, z boku i ukrywany automatycznie (Windows 10 albo narzędzie zewnętrzne).
- ☐ Skalowanie 100, 150 i 200%: ostra ikona, okno przy pasku.
- ☐ Dwa monitory o różnym skalowaniu.
- ☐ Tło akrylowe i zaokrąglone rogi (runner ma przezroczystość wyłączoną).

## Lista

- ✅ Sekcje: przypięte, projekty Compose, pojedyncze kontenery.
- ✅ Najechanie myszą pokazuje przyciski zamiast portu.
- ✅ Przełącznik kontenera i całego projektu, kręciołek w trakcie.
- ✅ Zajęty port: przełącznik wraca, pasek błędu mówi, co się stało.
- ✅ Menu wiersza, przypinanie, wyszukiwanie (`Ctrl+F`).
- ✅ Obsługa samą klawiaturą: strzałki, spacja, Enter, Esc.
- ☐ „Pokaż logi” otwiera terminal z logami prawdziwego kontenera.
- ☐ Narrator czyta nazwę i stan wiersza oraz zmianę stanu po przełączeniu.

## Silnik

- ✅ Ekran „Docker nie działa”, ostatnio znane kontenery, kolejka i start.
- ✅ Zatrzymanie silnika z potwierdzeniem.
- ☐ To samo z prawdziwym Docker Desktop, w tym „zwolnij pamięć” (`wsl --shutdown`).
- ☐ Uśpienie i wybudzenie komputera: stan odświeża się sam.
- ☐ Powiadomienie po awarii kontenera: `docker run --name test alpine sh -c "sleep 5; exit 1"`.

## Instalator

- ✅ `Setup.exe` instaluje na konto użytkownika, dodaje autostart i skrót w menu Start, otwiera okno.
- ✅ Aktualizacja do nowszej wersji przyciskiem „Uruchom ponownie”.
- ✅ Odinstalowanie usuwa program i autostart, zostawia ustawienia.
- ☐ Program startuje po zalogowaniu, bez otwierania okna.
- ☐ Ostrzeżenie SmartScreen da się ominąć według instrukcji z README.

## macOS i Linux

- ☐ macOS: ikona w pasku menu, okno pod paskiem, brak ikony w Docku, powiadomienie, autostart.
- ☐ GNOME z rozszerzeniem AppIndicator i KDE: ikona, okno, powiadomienie.
