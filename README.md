# AutoMiniDump — BSOD pod kontrolą w jednym kliknięciu

**Zamiast godzin w WinDbg — jeden plik raportu, gotowy do wklejenia na forum, do Cursora albo do inżyniera.**

AutoMiniDump to darmowe narzędzie konsolowe na **Windows 10/11**: znajduje **najnowszy minidump** (albo sensownie ogranicza się do `MEMORY.DMP`), odpala analizę przez **Microsoft `cdb` / `!analyze -v`**, dokłada **snapshot systemu** (CPU, RAM, dyski, sterowniki, BIOS tam gdzie Windows to widzi), opcjonalnie **fragment Event Logu** wokół czasu crasha i **porównanie z poprzednim raportem**. Na końcu masz czytelne **„Probably caused by”** i pełny log techniczny w jednym `.txt` — oraz opcjonalnie `.json` pod automatyzację.

---

## Pobierz i odpal (najszybsza ścieżka)

1. **Sklonuj repozytorium** (albo pobierz ZIP z zielonego przycisku **Code** na GitHubie):

   ```powershell
   git clone https://github.com/TWOJ-USER/autoMiniDump.git
   cd autoMiniDump
   ```

2. **Zbuduj jeden plik `.exe`** (self-contained, bez instalacji .NET na docelowej maszynie):

   ```powershell
   dotnet publish .\AutoMiniDump\AutoMiniDump.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
   ```

   Plik wynikowy znajdziesz w katalogu `publish` pod ścieżką typu:
   `AutoMiniDump\bin\Release\net8.0-windows10.0.17763.0\win-x64\publish\AutoMiniDump.exe`

   Alternatywa z profilem publikacji:

   ```powershell
   dotnet publish .\AutoMiniDump\AutoMiniDump.csproj -p:PublishProfile=FolderWinX64
   ```

3. **Uruchom** (Windows zapyta o uprawnienia administratora — to celowe, żeby czytać dumpy z `C:\Windows\...`):

   ```powershell
   .\AutoMiniDump.exe
   ```

4. Raport ląduje w **`Dokumenty\BSODReports`**, ścieżka jest na **schowku**, **Eksplorator plików** otwiera plik. Minidump jest też kopiowany do **`LastCrash`** — wygodnie pod dalszą analizę w IDE **bez** stałego admina.

---

## Dlaczego warto?

| Bez AutoMiniDump | Z AutoMiniDump |
|------------------|----------------|
| Szukanie `.dmp` po całym dysku | Automatycznie **najnowszy** crash |
| Ręczne odpalanie WinDbg i symboli | **`!analyze -v`** + cache symboli |
| „Co wkleić na forum?” | **Jeden gotowy raport** + skrót na końcu |
| Brzydki kontekst systemu | **Snapshot sprzętu / sterowników / OS** w tym samym pliku |

---

## Wymagania (krótko)

- **Windows 10 lub 11** (x64 lub ARM64 — dopasowanie do zainstalowanego `cdb`).
- **`cdb.exe`** z *Debugging Tools for Windows* (SDK). Narzędzie **nie bundluje** `cdb` (licencja Microsoftu). Domyślnie może **doinstalować SDK przez winget** (duży pakiet, może wyskoczyć UAC) — wyłączysz to flagą **`--no-bootstrap`**.
- **Internet** przy pierwszej analizie (pobranie symboli do `%LocalAppData%\AutoMiniDump\SymCache`).

Pełna lista flag, testów i uwag technicznych: **[DOKUMENTACJA-TECHNICZNA.md](DOKUMENTACJA-TECHNICZNA.md)** (EN, „jak w manualu”).

---

## Zastrzeżenie

**Symbole i `cdb` są produktem Microsoftu** — AutoMiniDump tylko uruchamia je lokalnie u Ciebie; nie dystrybuuje debuggera.

---

## Podłączenie do GitHuba (jednorazowo)

Na GitHubie utwórz **puste** repozytorium (bez README), potem:

```powershell
cd autoMiniDump
git remote add origin https://github.com/TWOJ-USER/autoMiniDump.git
git branch -M main
git push -u origin main
```

Opcjonalnie dodaj **Release** z gotowym `AutoMiniDump.exe` z kroku build — wtedy „pobierz rach-ciach” to dosłownie jeden link do assetu.

---

**AutoMiniDump** — mniej zgadywania po BSOD, więcej faktów w jednym raporcie.
