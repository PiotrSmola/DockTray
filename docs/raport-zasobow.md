# Raport: zużycie zasobów

W spoczynku DockTray nie zużywa procesora i nie odpytuje Dockera. Okno otwiera się szybciej, niż zakładał plan. **Jeden cel nie jest spełniony**: po pierwszym otwarciu okna program zostaje w tle z około 50 MB pamięci zamiast 40 MB. Dopóki okna nikt nie otworzył, zajmuje 15 MB.

## Wynik względem planu (Windows)

| Metryka | Cel | Wynik | Ocena |
| --- | --- | --- | --- |
| Procesor w spoczynku | 0% | 0 ms w ciągu 2 min | spełniony |
| Zapytania do Dockera w spoczynku | 0 | 0 | spełniony |
| Pamięć w tle przed pierwszym otwarciem | 40 MB | 15,4 MB | spełniony |
| Pamięć w tle 5,5 min po zamknięciu okna | 40 MB | 50,3 MB | **przekroczony o 10 MB** |
| Pamięć z otwartym oknem, 30 kontenerów | 80 MB | 53,4 MB | spełniony |
| Otwarcie gotowego okna | 100 ms | mediana 21 ms, 95. percentyl 24 ms, najdłuższe 126 ms | spełniony, z pojedynczym przekroczeniem |
| Otwarcie okna tworzonego od nowa | 300 ms | 246 ms pierwsze, 128 ms po 5 min przerwy | spełniony w tym pomiarze |
| Rozmiar na dysku | jak najmniejszy | 70 MB, instalator około 40 MB | bez progu |

„Pamięć” to pamięć prywatna procesu (Private Bytes). Menedżer zadań pokazuje mniej, bo liczy tylko pamięć aktualnie trzymaną w RAM: cały zbiór roboczy programu w tle spadł do 32 MB.

W testach interfejsu, na bardziej obciążonej maszynie, pojedyncze pierwsze otwarcia trwały do 601 ms. Celu 300 ms nie należy więc traktować jako gwarancji na wolnym komputerze.

## Pamięć w czasie

![Pamięć przy jednym otwarciu okna](pomiary/pamiec-przebieg.svg)

![Pamięć przy 200 otwarciach okna](pomiary/pamiec-200-otwarc.svg)

Pierwsze otwarcie ładuje WinUI i to ono kosztuje prawie 40 MB. Po zniszczeniu okna w pamięci .NET zostaje tylko 2,3 MB, więc resztę trzymają najpewniej biblioteki WinUI. Pozostają one wczytane do końca działania programu.

## Obciążenie i wycieki

- **100 kontenerów, 10 zdarzeń na sekundę przez minutę:** 0,9% jednego rdzenia przy zamkniętym oknie i 1,1% przy otwartym. Pamięć z otwartym oknem to 66 MB. Zdarzenia są łączone, więc na 600 zdarzeń przypada około 280 zapytań do Dockera.
- **200 otwarć okna:** liczba uchwytów i wątków nie rośnie (900 → 874 i 25 → 14), obiektów GDI jest stale 44. Pamięć rośnie z 56 do 66 MB, ale po zwolnieniu okna wraca do 49,5 MB, czyli tyle co po jednym otwarciu. To nie jest trwały wyciek.

## Co poprawiłem w trakcie badania

| Problem | Przed | Po |
| --- | --- | --- |
| Windows: po wielu otwarciach pamięć nie wracała do systemu, bo bezczynny program nie uruchamiał odśmiecania | 66,5 MB | 49,5 MB |
| Linux: sterownik OpenGL zajmował więcej niż reszta programu, teraz okno rysuje procesor | 100 MB w tle | 36 MB w tle |

## Linux

Pamięć prywatna razem z wczytanym kodem programu: 36 MB w tle przed otwarciem, 49 MB z otwartym oknem i tyle samo po zamknięciu. Po 60 otwarciach nadal 49 MB, 16 deskryptorów i 9 wątków. W spoczynku procesor zużył 0 ms w ciągu minuty przed otwarciem okna i 30 ms w ciągu 5,5 minuty po jego zamknięciu.

Port nie mieści się w 40 MB po otwarciu okna. Na macOS pomiaru nie było.

## Co można jeszcze zrobić

Najprostszy sposób na zejście poniżej 40 MB po otwarciu okna to ponowne uruchomienie programu w tle po 5 minutach bezczynności. Pamięć powinna wtedy wrócić do około 15 MB, ale ikona mogłaby na moment zniknąć, a zdarzenia z tej chwili mogłyby przepaść. Nie wprowadziłem tego, bo moim zdaniem 10 MB nie jest warte tego ryzyka.

## Jak mierzyłem

Windows: maszyna GitHub Actions (2 rdzenie AMD EPYC, Windows Server), wersja wydaniowa x64, prawdziwy pulpit, okno otwierane skrótem klawiszowym, Docker zastąpiony serwerem testowym. Linux: kontener z ekranem wirtualnym, 9 kontenerów w liście. Pomiar uruchamia ręcznie workflow „Pomiary”, a surowe próbki są w folderze [pomiary](pomiary).

Ograniczenia:

- Każdy scenariusz przeszedł raz przed poprawką i raz po niej, więc różnice rzędu kilku megabajtów lub kilkudziesięciu milisekund mogą być przypadkowe.
- Maszyna nie ma karty graficznej. Na zwykłym komputerze z Windows 11 pamięć i czasy mogą być inne.
- Spoczynek trwał 2 minuty, a nie 10 minut z planu. Wybudzeń procesora i zużycia baterii nie mierzyłem.
- Nie porównywałem programu z Docker Desktop.
