# Changelog

## [1.5.0] – 2026-12-22

### Dodane
- **Wykluczone aplikacje** (zgłoszenie #7): okna wybranych programów nigdy nie są przyciemniane, także gdy pracujesz w innym oknie. Programy dodaje się w ustawieniach z listy otwartych aplikacji albo wskazując plik .exe.

### Poprawione
- Gdy aplikacja (np. Mailbird) otwierała link w już uruchomionej przeglądarce, jej okno mogło zostać jasne aż do następnego przełączenia okna (zgłoszenie #6).

## [1.4.2] – 2026-12-15

### Poprawione
- Przy włączonych efektach przezroczystości Windows pasek zadań był przyciemniony, nawet gdy opcja „Przyciemniaj pasek zadań” była wyłączona (warstwa przyciemnienia przebijała przez półprzezroczysty pasek), a po jej włączeniu – podwójnie. Teraz pasek przyciemnia tylko jego własna warstwa i tylko przy włączonej opcji.

## [1.4.1] – 2026-12-13

### Poprawione
- Po zmianie języka zamknięte listy „Opóźnienie przyciemniania” i „Wiele ekranów” pokazywały wybraną wartość w poprzednim języku (błąd był też w 1.3).

## [1.4.0] – 2026-12-13

### Dodane
- **Zmiana skrótu klawiszowego** (nowa karta „Skrót klawiszowy” w ustawieniach, wzorowana na PowerToys): kliknij klawisze, naciśnij nową kombinację i zapisz. Okno pokazuje klawisze na bieżąco, odrzuca skróty bez Ctrl, Alt lub Win, ostrzega, gdy kombinacja jest zajęta przez inną aplikację lub Windows, oraz gdy Ctrl+Alt może blokować znaki z Alt Gr. **Przywróć domyślny** wraca do Ctrl+Alt+H, **Usuń skrót** wyłącza go.
- Pierwsze uruchomienie zawsze otwiera okno ustawień z informacją, że FocusHaze działa w zasobniku obok zegara i jak go włączyć skrótem.
- Wersja ze Sklepu po ok. 7 dniach używania jednorazowo prosi o ocenę (systemowe okno Microsoft Store, przy otwarciu ustawień).

### Poprawione
- Gdy aplikacja chowała się do zasobnika, a fokus przechodził na pasek zadań, ekran mógł zostać przyciemniony (zgłoszenie #4, poprawka od CloudedQuartz, PR #5).

## [1.3.1] – 2026-11-27

### Zmienione
- Menu ikony w zasobniku (prawy klik) wygląda teraz jak inne menu Windows 11 i dopasowuje się do jasnego albo ciemnego motywu. Pozycje bez zmian: Ustawienia, Przyciemnianie (Ctrl+Alt+H) i Zakończ.
- Mniejsze zużycie pamięci w tle: kilka sekund po starcie albo po zamknięciu okna ustawień lub menu FocusHaze oddaje Windows nieużywaną pamięć i zajmuje tylko ok. 2–4 MB (wcześniej 25–100 MB w Menedżerze zadań).

## [1.3.0] – 2026-11-27

### Dodane
- Tryb **Każdy ekran osobno** (ustawienie „Wiele ekranów”): na każdym monitorze jasne zostaje okno używane tam ostatnio, a nie tylko jedno aktywne okno na wszystkich ekranach.
- **Opóźnienie przyciemniania** (od „Natychmiast” do 5 minut): po przełączeniu okna poprzednie zostaje jasne przez ustawiony czas, a potem płynnie się przyciemnia.
- Opcja **Przyciemniaj pasek zadań**, na każdym ekranie i przy każdym położeniu paska. Gdy używasz paska, menu Start albo zasobnika, pasek wraca do pełnej jasności.

### Poprawione
- Otwarcie Eksploratora plików albo aplikacji ze Sklepu (np. Kalkulatora) zdejmowało przyciemnienie ze wszystkich ekranów, aż do kliknięcia innego okna.

## [1.2.0] – 2026-10-11

### Dodane
- Pakiet MSIX do Microsoft Store, z autostartem przez `StartupTask`. Jeśli autostart wyłączono w Ustawieniach Windows, aplikacja to pokazuje.
- Polityka prywatności (`PRIVACY.md`), opisy do Sklepu w 14 językach, zrzuty i notatki dla certyfikacji (`docs/store`).
- Nieoczekiwane błędy trafiają do lokalnego `error.log`, zamiast zamykać aplikację.

## [1.1.0] – 2026-10-09

### Zmienione
- Nowa nazwa: **FocusHaze** (dawniej WinDimmer), bo nazwa WinDimmer jest już zajęta w Microsoft Store. Ustawienia i autostart z WinDimmera są przenoszone automatycznie przy pierwszym uruchomieniu.

## [1.0.3] – 2026-10-08

### Poprawione
- Płynne przejścia: przy zmianie okna przyciemnia się płynnie tylko okno, które straciło fokus. Reszta ekranu nie miga już od zera do ustawionej wartości.

## [1.0.2] – 2026-10-08

### Zmienione
- Uporządkowana paczka zip: w głównym folderze są tylko `WinDimmer.exe` (mały launcher) i `LICENSE`, a cała aplikacja (DLL, .NET, Windows App SDK, języki) jest w podfolderze `app`.

## [1.0.1] – 2026-10-08

### Zmienione
- Domyślna intensywność to teraz 50%, a domyślny czas przejścia 500 ms (dotyczy nowych instalacji)

### Poprawione
- Otwarcie okna ustawień resetowało intensywność do 5% i czas przejścia do 50 ms

## [1.0.0] – 2026-10-08

Pierwsze wydanie.

### Dodane
- Przyciemnianie wszystkich okien poza aktywnym półprzezroczystą zasłoną, przez którą przechodzą kliknięcia
- Regulacja intensywności (5–90%) i koloru zasłony, z gotowymi kolorami do wyboru
- Płynne przejścia przy zmianie okna, z regulowanym czasem trwania
- Przyciemnianie wszystkich monitorów albo tylko tego z aktywnym oknem
- Ikona w zasobniku systemowym z menu kontekstowym
- Globalny skrót Ctrl+Alt+H do włączania i wyłączania przyciemniania
- Opcjonalne uruchamianie razem z Windows (od razu w zasobniku)
- Działa tylko jedna kopia aplikacji
- 14 języków interfejsu przełączanych na żywo: EN, PL, DE, FR, ES, IT, PT, NL, UK, RU, TR, JA, KO, ZH-Hans
- Wersje dla x64 i ARM64, nie wymagają instalowania .NET ani Windows App SDK
- Licencja MIT
