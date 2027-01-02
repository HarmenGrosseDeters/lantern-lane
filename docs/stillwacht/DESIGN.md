# Design-Konzept: STILLWACHT (Revision 5)
*Zufallsfreies Schleich-Taktik-RPG für eine 3-Helden-Gruppe*

---

## 1. Leitsatz & Grundprinzip

> **„Ein komplett zufallsfreies 3-Helden-Taktik-RPG, in dem umbaubare Kombo-Ketten, Gassen-Requisiten, Rückstoß-Kollisionen, überschwappende Zustände und doppelschneidige Helden-Macken unberechenbare Kettenreaktionen ohne Würfelglück erzeugen — während eine Lärm-Uhr endloses Abwarten verhindert und jeder Alarm die erreichbaren Pfade vor dir umbaut.“**

- **100 % kein Kampfzufall:** kein `% Krit`, kein `% Ausweichen`, keine Schadensspanne.
- **Freies Rückgängig (`Undo`, Taste `Z`) bis Rundenende:** Da es keinen Zufall gibt, verrät Undo nichts und lädt zu mutigen 3-Helden-Ketten, Requisiten-Experimenten und Positions-Tricks ein.
- **Alle Waffen kosten 1 AP:** Basis-Aktionsbudget sind **3 Team-AP** pro Runde (+1 AP bei Hinterhalt, +1 AP einmal pro Runde durch eine 2-Helden-Reaktion, +1 AP in der Folgerunde nach erfolgreichem Ausweichen).
- **Keine doppelten Optionen:** Shop, Belohnungen, Talente, Waffen-Umbauten, Helden-Macken und aufeinanderfolgende Ereignisse (8 einzigartige Gassen-Ereignisse) sind garantiert duplikatfrei.

---

## 2. Kombo-Ketten, Chaos-Systeme & Langzeit-Kombinierbarkeit

### 2.1 Grund-Reaktionen (hinterlassen Anschluss-Zustände)

| Grundstoff | + Auslöser | Reaktion | Wirkung | Hinterlässt | Extra-Lärm |
|---|---|---|---|---|---|
| **🫗 Öl** | **⚒ Wucht** | **Ausgerutscht** | +5 Schaden, −50 % Angriff, streift Block ab, **bricht dauerhaft 1 Rüstung**, hebt Wächter-Deckung & Wachsam-Gegenschlag auf — **und stößt das Ziel 1 Platz nach rechts!** | **👁 Markiert** | `0` |
| **👁 Markiert** | **Präzise** | **Meuchelschlag** | **2× Schaden** (verbraucht Markierung). | **🩸 +3 Blutung** *(wenn Ziel überlebt)* | `0` |
| **🩸 Blutung** / **👁 Markiert** | **🤐 Knebel** | **Verstummt** | **Bricht Alarm-/Sammelruf-Aktionen lautlos ab** & −50 % Angriff, deaktiviert Lichtkegel/Resonanz/Wachsam. | — | `0` |
| **🫗 Öl** | **🔥 Feuer** *(inkl. Bleipistole!)* | **Stichflamme** | +9 Schaden Ziel, +5 Schaden alle anderen, +3 Brand (verbraucht Öl). | — | `+2` *(Pulverschütze: `+1`)* |

- **2-Helden-Kettenbonus (+1 AP zurück, 1×/Runde):** Wenn **zwei verschiedene Helden** durch **AP-Einsatz** eine Reaktion erzeugen, gibt es 1 AP zurück. Solo-Kombos und passive Markierungen funktionieren, geben aber keinen AP zurück.
- **Preis:** Wer aktiv angreift, verliert in dieser Runde seine passive Platz-Aktion.
- **Pulverschütze-Kontrolle:** Die erste laute Waffe pro Kampf macht `−1 Lärm`, und **eigene ausgelöste Reaktionen** (z. B. *Stichflamme* nach Öl) machen zusätzlich `−1 Lärm`.

### 2.2 Deterministische Chaos-Systeme (Revision 5)

Vier streng deterministische Systeme sorgen für Kettenreaktionen und kreative Kampfmomente — jederzeit vollständig über `Undo (Z)` ausprobierbar:

1. **Interaktive Gassen-Requisiten (1 festes Requisit pro Kampf):**
   Jeder Kampf bietet genau ein anklickbares Requisit (per Waffe direkt anvisierbar oder durch Lärm automatisch ausgelöst):
   - **🛢 Teerfass:** Normaler Treffer tränkt **alle** lebenden Gegner mit **🫗 Öl**; ein **🔥 Feuer-Treffer** sprengt sofort eine Ketten-Stichflamme (`9 Schaden + 🔥3` an alle, `+2 Lärm`, beim Pulverschützen `+1`).
   - **🏮 Lockere Hängelaterne:** Stürzt bei direktem Treffer **oder automatisch ab Lärm ≥ 4** auf den vordersten Gegner (`10 Schaden, 🔥3 Brand & ★ Betäubt`).
   - **🐀 Rattenkäfig:** Öffnet sich bei direktem Treffer **oder einer lauten Spieler-Aktion (≥ 3 Lärm)** — der freigelassene Schwarm beißt jede Runde die **schwächste lebende Einheit im Raum** (**Gegner ODER Held!**) für `6 Schaden + 🩸3` (das nächste Opfer wird live angezeigt).
   - **💨 Dampfventil:** Treffer hüllt die Gasse in Dampf (`+1 💨 Ausweichen` für alle lebenden Helden, löscht alle 🔥 Brände & erlischt aktive Fackelträger).

2. **Rückstoß-Kollision, Ketten-Stichflamme & Armbrust-Fremdfeuer:**
   - **Rückstoß & Kollision:** **Ausgerutscht** schiebt das Ziel **1 Platz nach rechts** in den nächsten lebenden Nachbarn (`💥 je 5 Kollisionsschaden`, überträgt halben 🔥 Brand / halbe 🩸 Blutung; die Zielauswahl wandert mit).
   - **Kostenlose Ketten-Stichflamme (`0 Lärm!`):** Rutscht ein **brennender** Gegner in einen **eingeölten** Nachbarn, explodiert dieser sofort für `+9 Schaden, 🔥3 Brand` und `5 Funken-Schaden` an alle übrigen Gegner — **komplett lautlos!**
   - **🎯 Fremd-Feuer:** Steht ein **ausgerutschter** Gegner im Feld, stolpert er in die Schusslinie jedes aktiven, unbetäubten **Armbrustschützen** — der Schütze trifft statt deiner Helden seinen eigenen Verbündeten (inkl. `+6 Blutspur`-Bonus, falls der getroffene Verbündete nach dem DoT-Tick noch blutet; wird live als `🎯 FREMD-FEUER`-Absicht angezeigt).

3. **Überschwappende Zustände beim Tod:**
   - Fällt ein Gegner (durch direkten Treffer, Kollision oder DoT), schwappen **🫗 Öl**, **halber 🔥 Brand** (aufgerundet, min. 1) und **halbe 🩸 Blutung** (aufgerundet, min. 1) einmalig auf den **nächsten lebenden Nachbarn** über — jede Eliminierung füttert direkt die nächste Kombo.

4. **Doppelschneidige Helden-Macken (`🎭 Macken`):**
   Über den **🕶 Schwarzmarkt** (`10 Gold`, 1×/Besuch, gecacht) oder das 8. Ereignis (**Der Flüster-Kurpfuscher**) kann jeder Held genau eine einzigartige, regelbrechende Macke erhalten (1 aus 3 eindeutig, pro Besuch gecacht):
   - **Glocken-Echo:** Eigene Reaktionen wirken doppelt (`+10` Ausgerutscht & `−2` Rüstung, `2,5×` Meuchelschlag & `+6🩸`, `+18/+10` Stichflamme, `−1` Zusatz-Lärm bei Verstummt) — **Haken:** jede ausgelöste Reaktion erzeugt `+2 Extra-Lärm`.
   - **Nervöser Abzug:** Feuert gratis einen Reflex-Schuss (`7 Schaden`) auf jeden Gegner, der Alarm oder Sammelruf startet (kann schwache Späher mitten im Alarm stoppen!) — **Haken:** jeder Reflex-Schuss erzeugt `+1 Extra-Lärm`.
   - **Ölfinger:** Jeder Angriff tränkt Ziel **und** nächsten lebenden Nachbarn rechts in **🫗 Öl** — **Haken:** Angriffe ohne Reaktion erzeugen `+1 Extra-Lärm`.
   - **Brennende Spur:** Platztausch (`⇄`) ist **2× pro Kampf** möglich und fügt allen Gegnern `4 Feuerschaden + 🔥3 Brand` zu (`+6` extra gegen eingeölte Ziele, verbraucht Öl) — **Haken:** beide getauschten Helden verlieren je `3 HP` (min. `1 HP`).

### 2.3 Reaktions-Umbauten (A1 — Kettenglieder verbiegen)
- **Öl-Klinge (Relikt):** *Meuchelschlag* hinterlässt zusätzlich **🫗 Öl** → Rückkopplung zurück zu Wucht oder Feuer.
- **Schattenfunke (Relikt):** *Stichflamme* legt **👁 Markiert** auf alle getroffenen Nebenziele.
- **Kettenschweigen (Talent):** *Verstummt* senkt Lärm um **−2** und überträgt **🩸 +3 Blutung** auf einen Nachbarn.
- **Brandwucht (Talent):** *Ausgerutscht* auf einem brennenden Ziel verdoppelt dessen Brand und stößt **+6 Schaden** auf einen Nachbarn.

### 2.4 Waffen-Umbau (A2 — Tags & Effekte anbauen)
Am **Unterschlupf** (kostenlos), in der **stillen Werkstatt** (Ereignis) oder beim **Händler** (20 Gold, 1×/Besuch) erhält eine Waffe bis zu **2 Umbauten** (1 aus 3 eindeutig, pro Besuch gecacht):
- **Öl-Beschichtung** (`+🫗 Öl`), **Knebel-Haken** (`+gag`), **Schattenschliff** (`+precise`), **Bleikern** (`+heavy`), **Späher-Kerbe** (`+👁 Markiert`), **Filz-Dämpfer** (`−1 Lärm`).

### 2.5 Passive Platz-Aktionen füttern die Offensive (A3)

| Platz | Passiv | Sofortwirkung | Offensiv-Lohn in der Folgerunde |
|---|---|---|---|
| **Front** | **🛡 Schildwall** | +9 Block (Glöckner +13) & fängt 1 Angriff auf Mitte/Back ab | Blockt Front mind. 1 Treffer → **`⚡ Wucht-Ladung`** (nächste Wucht-Waffe: **+5 Schaden & 0 Lärm**). |
| **Mitte** | **🔇 Schalldämpfer** | −1 Lärm (Aschenhexe −2, über Uhr-Boden & < 8) & legt **👁 Markiert** | Wurde Lärm tatsächlich gesenkt → **+4 Block** für Mitte. |
| **Back** | **💨 Ausweichschritt** | +1 sicheres Ausweichen (max. 2) & +2 HP | Weicht Back einem Angriff aus → Angreifer wird **👁 Markiert** (AP-kettenfähig!) & **+1 AP** in der Folgerunde. |

### 2.6 Kontrollierter Glockensturm (A4 — Schwarzmarkt-Archetyp)
Ab **Stadt-Unruhe 4** schließen reguläre Händler und ein **🕶 Schwarzmarkt** öffnet auf einem erreichbaren Knoten voraus mit teuren, lauten Spezialwaffen (*Kanonenrohr*, *Schrapnell-Mine*), **🩹 Schmuggel-Verband (14 G → +35 % HP)**, **🎭 Macke prägen (10 G)** und den zwei Alarm-Relikten (*Schockwelle* & *Glocken-Trotz*).

---

## 3. 8-Stationen-Akte, Lärm-Uhr, Patrouillen & Boss-Sabotage

### Akt-Aufbau (8 Stationen vor dem Boss = 9 Reihen pro Akt)
- Jeder Akt besteht aus **8 Stationen** vor dem Boss (Reihen `1–8`, Boss auf Reihe `9`), inklusive **2 Unterschlüpfen** (Reihe 4 und Reihe 8), **8 einzigartigen Gassen-Ereignissen** und einer **Boss-Sabotage-Reihe** (Reihe 6).
- **Start-Lärm übersteigt nie 2** (stiller Sieg bleibt immer möglich).
- **Hinterhalt (+1 AP Runde 1 & Gegner zögern bei Alarm)** kommt nach einem stillen Sieg (`peakNoise ≤ 3`) oder passenden Ereignissen.
- **Alarm-Kartenumbau (strikt erreichbar):** Jeder Alarm (`peakNoise ≥ 8`) wählt per Vorwärts-BFS ausschließlich **erreichbare** künftige Knoten: 1 Knoten wird zur **☠ Patrouille** (löst beim Betreten *immer* ein Patrouillen-Gefecht aus — auch auf Ereignissen, Händlern oder Unterschlüpfen) und 1 anderer Knoten auf einer anderen Spur wird zum **📦 Ungesicherten Lager**.

### Boss-Sabotage unterwegs (Reihe 6, zwei Flanken pro Akt)
- **Akt I — Wachthauptmann:** **✂️ Sammelhorn verstopfen** (kein Späher-Nachruf, `0` Alarm-Lärm) oder **✂️ Rüstkammer sabotieren** (`0` Start-Rüstung, max. `1`, startet in **🫗 Öl**).
- **Akt II — Hoher Glöckner:** **✂️ Glockenseil kappen** (`STURMGLOCKE` stumm, Lärm-Uhr 2 Runden später) oder **✂️ Fackelöl verwässern** (Fackelträger erloschen & `−40 %` HP, Boss startet in **🫗 Öl**, Immunität 3 Runden aus).

### Feste Runden-Reihenfolge
1. **Spieler-Aktionen** *(Lärm ≥ 4 löst sofort eine lockere Hängelaterne aus; Lärm 12 löst Hetzjagd sofort aus)*
2. **Passive Platz-Aktionen**
3. **Lärm-Prüfung (Noise Check):**
   - Hebt Lärm mindestens auf den **Uhr-Boden** (`R4: 2, R5: 4, R6: 6, R7: 8`; Bosse 2 Runden später, mit gekapptem Glockenseil 4 Runden später).
   - **4+:** 1 Wachhund *(0 Beute)*. **8+ (Alarm):** alle lebenden Gegner werden **alarmiert (+4 Block & +2 dauerhafter Angriff)** und 1 Stadtwächter stürmt herein *(0 Beute)*. **12:** Verfolger-Glockenläuter.
4. **Gegner-Phase** *(Blutung/Brand → Tod-Überschwappen → Lichtkegel → Rattenschwarm → Reflex-Schuss / Gegner-Absichten inkl. Fremd-Feuer → Helden-Blutung → Boss-Immunitätswechsel)*.

---

## 4. Gegner-Pakte & Bosse (B1–B4)

Alle Gegner zeigen **diese Runde und die nächste Runde** (2-Runden-Vorschau). Alarm-Aktionen liegen auf Runde 2, damit man in Runde 1 gezielt planen kann.

- **Wächter + Späher (Deckung & Rüstung 3):** Stadtwächter starten mit **3 Rüstung** und decken Späher gegen Einzelziele ab, bis der Wächter ausgerutscht oder besiegt ist.
- **Wachhund + Armbrustschütze (Blutspur & Fremd-Feuer):** Armbrustschützen richten **+6 Extraschaden** gegen blutende Ziele an — stolpert jedoch ein **ausgerutschter** Verbündeter in die Schusslinie, trifft der Bolzen stattdessen ihn selbst.
- **Fackelträger (Lichtkegel):** Streicht zu Beginn der Gegner-Phase `1× 💨 Ausweichen`, solange er nicht erloschen, ausgerutscht, verstummt oder betäubt ist.
- **Glockenläuter (Resonanz):** Solange er lebt und nicht verstummt ist, erzeugt jede laute Aktion (`Lärm ≥ 2`) **+1 Extra-Lärm**.
- **Elite-Wachsamkeit (Gegenschlag):** Elite-Wächter und -Glockenläuter verursachen **4 Gegenschaden** bei direkten Treffern, bis sie ausgerutscht, verstummt oder betäubt sind.
- **Akt-I-Boss (Wachthauptmann):** Alle 3 Runden **Sammelruf** (`+1 Rüstung`, ruft 1 Gassenspäher nach, `+4 Lärm`).
- **Akt-II-Boss (Hoher Glöckner):** Immun gegen die **Reaktion der Vorrunde** (sichtbar angezeigt) und läutet die **Sturmglocke**.

---

## 5. Lokal testen & ausführen

- **Im Browser spielen:** `prototypes/stillwacht/index.html` direkt im Browser öffnen (100 % eigenständig, keine externen Abhängigkeiten).
- **Regel-Tests (27 Unit-Tests) & 4-Strategien-Benchmark (1.000 Seeds pro Profil):**
  ```bash
  node prototypes/stillwacht/test_stillwacht.mjs 1000
  ```
