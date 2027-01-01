# Design-Konzept: STILLWACHT (Revision 3)
*Zufallsfreies Schleich-Taktik-RPG für eine 3-Helden-Gruppe*

---

## 1. Leitsatz & Grundprinzip

> **„Ein komplett zufallsfreies 3-Helden-Taktik-RPG, in dem umbaubare Kombo-Ketten zwischen deinen Helden Gegner lautlos zerlegen, eine Lärm-Uhr endloses Abwarten verhindert — und jeder Alarm die Stadt vor dir umbaut.“**

- **100 % kein Kampfzufall:** kein `% Krit`, kein `% Ausweichen`, keine Schadensspanne.
- **Freies Rückgängig (`Undo`, Taste `Z`) bis Rundenende:** Da es keinen Zufall gibt, verrät Undo nichts und lädt zu mutigen 3-Helden-Ketten ein.
- **Alle Waffen kosten 1 AP:** Basis-Aktionsbudget sind **3 Team-AP** pro Runde (+1 AP bei Hinterhalt, +1 AP einmal pro Runde durch eine 2-Helden-Reaktion, +1 AP in der Folgerunde nach erfolgreichem Ausweichen).
- **Keine doppelten Optionen:** Shop, Belohnungen, Talente, Waffen-Umbauten und aufeinanderfolgende Ereignisse sind garantiert duplikatfrei.

---

## 2. Kombo-Ketten & Langzeit-Kombinierbarkeit (A1–A4)

### 2.1 Grund-Reaktionen (hinterlassen Anschluss-Zustände)

| Grundstoff | + Auslöser | Reaktion | Wirkung | Hinterlässt | Extra-Lärm |
|---|---|---|---|---|---|
| **🫗 Öl** | **⚒ Wucht** | **Ausgerutscht** | +5 Schaden, −50 % Angriff, streift Block ab, **bricht dauerhaft 1 Rüstung**, hebt Wächter-Deckung & Wachsam-Gegenschlag auf. | **👁 Markiert** | `0` |
| **👁 Markiert** | **Präzise** | **Meuchelschlag** | **2× Schaden** (verbraucht Markierung). | **🩸 +3 Blutung** *(wenn Ziel überlebt)* | `0` |
| **🩸 Blutung** / **👁 Markiert** | **🤐 Knebel** | **Verstummt** | **Bricht Alarm-/Sammelruf-Aktionen lautlos ab** & −50 % Angriff, deaktiviert Lichtkegel/Resonanz/Wachsam. | — | `0` |
| **🫗 Öl** | **🔥 Feuer** *(inkl. Bleipistole!)* | **Stichflamme** | +9 Schaden Ziel, +5 Schaden alle anderen, +3 Brand (verbraucht Öl). | — | `+2` |

- **2-Helden-Kettenbonus (+1 AP zurück, 1×/Runde):** Wenn **zwei verschiedene Helden** durch **AP-Einsatz** eine Reaktion erzeugen, gibt es 1 AP zurück. Solo-Kombos und passive Markierungen funktionieren, geben aber keinen AP zurück.
- **Preis:** Wer aktiv angreift, verliert in dieser Runde seine passive Platz-Aktion.

### 2.2 Reaktions-Umbauten (A1 — Kettenglieder verbiegen)
Relikte und Talente ändern, *was* eine Reaktion hinterlässt — so entsteht in jedem Run eine eigene Ketten-Maschine:
- **Öl-Klinge (Relikt):** *Meuchelschlag* hinterlässt zusätzlich **🫗 Öl** → Rückkopplung zurück zu Wucht oder Feuer.
- **Schattenfunke (Relikt):** *Stichflamme* legt **👁 Markiert** auf alle getroffenen Nebenziele.
- **Kettenschweigen (Talent):** *Verstummt* senkt Lärm um **−2** und überträgt **🩸 +3 Blutung** auf einen Nachbarn.
- **Brandwucht (Talent):** *Ausgerutscht* auf einem brennenden Ziel verdoppelt dessen Brand und stößt **+6 Schaden** auf einen Nachbarn.

### 2.3 Waffen-Umbau (A2 — Tags & Effekte anbauen statt „+2 Schaden“)
Am **Unterschlupf** (kostenlos), in der **stillen Werkstatt** (Ereignis) oder beim **Händler** (20 Gold, 1×/Besuch) erhält eine Waffe bis zu **2 Umbauten** (1 aus 3 eindeutig):
- **Öl-Beschichtung:** legt zusätzlich **🫗 Öl** aufs Ziel.
- **Knebel-Haken:** fügt Tag `gag` hinzu (lautloses Verstummen).
- **Schattenschliff:** fügt Tag `precise` hinzu (Meuchelschlag 2× auf Markiert).
- **Bleikern:** fügt Tag `heavy` hinzu (Ausgerutscht auf Öl).
- **Späher-Kerbe:** legt zusätzlich **👁 Markiert** aufs Ziel.
- **Filz-Dämpfer:** senkt Waffen-Lärm dauerhaft um `−1`.

### 2.4 Passive Platz-Aktionen füttern die Offensive (A3)
Helden, die in einer Runde keine Waffe einsetzen, lösen am Zugende automatisch ihren Platz-Schutz aus — und bereiten die Folgerunde vor:

| Platz | Passiv | Sofortwirkung | Offensiv-Lohn in der Folgerunde |
|---|---|---|---|
| **Front** | **🛡 Schildwall** | +9 Block (Glöckner +13) & fängt 1 Angriff auf Mitte/Back ab | Blockt Front mind. 1 Treffer → **`⚡ Wucht-Ladung`** (nächste Wucht-Waffe: **+5 Schaden & 0 Lärm**). |
| **Mitte** | **🔇 Schalldämpfer** | −1 Lärm (Aschenhexe −2, über Uhr-Boden & < 8) & legt **👁 Markiert** | Wurde Lärm tatsächlich gesenkt → **+4 Block** für Mitte. |
| **Back** | **💨 Ausweichschritt** | +1 sicheres Ausweichen (max. 2) & +2 HP | Weicht Back einem Angriff aus → Angreifer wird **👁 Markiert** (AP-kettenfähig!) & **+1 AP** in der Folgerunde. |

### 2.5 Kontrollierter Glockensturm (A4 — Schwarzmarkt-Archetyp)
Ab **Stadt-Unruhe 4** schließen reguläre Händler und ein **🕶 Schwarzmarkt** öffnet mit teuren, lauten Spezialwaffen (*Kanonenrohr*, *Schrapnell-Mine*) und zwei Alarm-Relikten:
- **Schockwelle:** Bei Lärm ≥ 8 betäubt jeder Kill sofort einen überlebenden Nachbarn.
- **Glocken-Trotz:** Bei Lärm ≥ 8 erhält die Party jede Runde **+4 Block & +3 Waffenschaden**.

---

## 3. Lärm-System mit Uhr & dynamischer Karte

### Feste Runden-Reihenfolge
1. **Spieler-Aktionen** *(nur Lärm **12** löst Hetzjagd sofort aus)*
2. **Passive Platz-Aktionen**
3. **Lärm-Prüfung (Noise Check):**
   - Hebt Lärm mindestens auf den **Uhr-Boden** (`R4: 2, R5: 4, R6: 6, R7: 8`; Bosse 2 Runden später).
   - Der **Höchstwert aller Lärm-Prüfungen (`peakNoise`)** bestimmt Belohnung & Kartenfolgen. Ein einzelner `+4`-Schlag ab 0 wird verziehen, wenn Mitte dämpft (`4 − 1 = 3`).
   - **4+:** 1 Wachhund *(0 Beute)*. **8+ (Alarm):** alle lebenden Gegner werden **alarmiert (+4 Block & +2 dauerhafter Angriff)** und 1 Stadtwächter stürmt herein *(0 Beute)*. **12:** Verfolger-Glockenläuter.
4. **Gegner-Phase** *(Blutung/Brand → Lichtkegel → Gegner-Absichten → Helden-Blutung → Boss-Immunitätswechsel)*.

### Kartenfolgen
- **Start-Lärm übersteigt nie 2** (stiller Sieg bleibt immer möglich).
- **Hinterhalt (+1 AP Runde 1 & Gegner zögern bei Alarm)** kommt **nur nach einem stillen Sieg** (`peakNoise ≤ 3`).
- **Jeder Alarm (`peakNoise ≥ 8`)** verwandelt **1 Knoten voraus** in eine **☠ Patrouille** und **1 anderen Knoten** in ein **📦 Ungesichertes Lager** (Extra-Beute ohne Kampf).

---

## 4. Gegner-Pakte & Bosse (B1–B4)

Alle Gegner zeigen **diese Runde und die nächste Runde** (2-Runden-Vorschau). Alarm-Aktionen liegen auf Runde 2, damit man in Runde 1 gezielt planen kann.

- **Wächter + Späher (Deckung & Rüstung 3):** Stadtwächter starten mit **3 Rüstung** und decken Späher gegen Einzelziele ab, bis der Wächter ausgerutscht oder besiegt ist.
- **Wachhund + Armbrustschütze (Blutspur):** Armbrustschützen richten **+6 Extraschaden** gegen blutende Helden an.
- **Fackelträger (Lichtkegel):** Streicht zu Beginn der Gegner-Phase `1× 💨 Ausweichen`, solange er nicht ausgerutscht, verstummt oder betäubt ist.
- **Glockenläuter (Resonanz):** Solange er lebt und nicht verstummt ist, erzeugt jede laute Aktion (`Lärm ≥ 2`) **+1 Extra-Lärm**.
- **Elite-Wachsamkeit (Gegenschlag):** Elite-Wächter und -Glockenläuter verursachen **4 Gegenschaden** bei direkten Treffern, bis sie ausgerutscht, verstummt oder betäubt sind.
- **Akt-I-Boss (Wachthauptmann):** Führt alle 3 Runden einen **Sammelruf** aus (`+1 Rüstung`, ruft 1 Gassenspäher nach, `+4 Lärm`) — lässt sich lautlos knebeln.
- **Akt-II-Boss (Hoher Glöckner):** Ist gegen die **Reaktion immun, die in der Vorrunde gegen ihn eingesetzt wurde** (sichtbar angezeigt).

---

## 5. Lokal testen & ausführen

- **Im Browser spielen:** `prototypes/stillwacht/index.html` direkt im Browser öffnen (100 % eigenständig, keine externen Abhängigkeiten).
- **Regel-Tests & 4-Strategien-Benchmark:**
  ```bash
  node prototypes/stillwacht/test_stillwacht.mjs 200
  ```
