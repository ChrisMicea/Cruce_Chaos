# Cruce Chaos — Reguli

Regulile complete și oficiale, așa cum sunt implementate în joc.

Acest document este sursa unică de adevăr pentru desfășurarea jocului. El este
derivat din motorul de joc aflat în `Assets/_Project/Scripts/Core/`; dacă vreodată
codul și acest document se contrazic, unul dintre ele are o eroare — corectați
neconcordanța, nu le lăsați să se depărteze unul de celălalt.

> Versiunea în limba engleză (`RULES.md`) este documentul principal. Aceasta este
> traducerea lui în română.

---

## 1. Pachetul de cărți

Un pachet de 24 de cărți (pachetul unguresc de „Cruce"). Patru culori, câte șase
valori fiecare.

### Culorile

Motorul de joc redenumește culorile tradiționale. Sunt date ambele denumiri, ca
documentul să corespundă atât grafic, cât și materialelor de referință:

| Denumirea din joc | Română / tradițional | Anotimp |
|---|---|---|
| Red   | Roșu   | Primăvara |
| Bell  | Dubă   | Vara |
| Green | Verde  | Toamna |
| Acorn | Ghindă | Iarna |

Nicio culoare nu este, implicit, mai tare decât alta; singura culoare
privilegiată este **tromful** rundei (vezi §5).

### Valorile — puncte vs. putere

Fiecare valoare are două numere independente pe care jucătorii nu trebuie să le
confunde:

- **Puncte** — cât valorează cartea pentru scorul tău atunci când o câștigi.
- **Putere** — cum câștigă cartea levatele (o putere mai mare bate o putere mai
  mică în cadrul aceleiași culori).

| Valoare | Puncte | Putere (forța la levată) |
|---------|:------:|:------------------------:|
| As (Ace)     | 11 | cea mai mare |
| Zece (Ten)   | 10 | a 2-a |
| Patru (Four) | 4  | a 3-a |
| Trei (Three) | 3  | a 4-a |
| Doi (Two)    | 2  | a 5-a |
| Nouă (Nine)  | 0  | cea mai mică |

Așadar, ordinea de câștigare a levatei în cadrul unei culori este
**As > Zece > Patru > Trei > Doi > Nouă**.

**Total puncte în pachet: 120** = 4 culori × (11 + 10 + 4 + 3 + 2 + 0).

---

## 2. Modurile de joc

O partidă este unul dintre cele patru moduri, ales din meniu. Fiecare fixează
numărul de jucători, componența echipelor și modul de împărțire a cărților pe
toată durata partidei.

| Mod | Jucători | Echipe | Cărți împărțite fiecăruia | Cărțile rămase |
|---|:---:|---|:---:|---|
| **1v1** | 2 | individual | 8 | **Teanc de tras** — 8 cărți rămân cu fața în jos; fiecare trage câte una după fiecare levată, până la epuizarea teancului |
| **2v2 Clasic** | 4 | 2 echipe (locuri opuse la masă: 0&2 vs 1&3) | 6 | **Toate împărțite** — nu rămân cărți |
| **2v2 Draft** („cu surprize") | 4 | 2 echipe (0&2 vs 1&3) | 5 | **Dezvăluire & draft** — 4 cărți rămase sunt întoarse cu fața în sus; fiecare jucător alege (draftează) una (vezi §6) |
| **1v1v1** | 3 | individual (fiecare pe cont propriu) | 7 | **Dezvăluire & draft** — 3 cărți rămase dezvăluite; fiecare jucător draftează una |

Echipele la 2v2 sunt cele două locuri **opuse** unul altuia, așa încât partenerii
stau față în față la masă, iar ordinea turelor alternează între cele două echipe.

O rundă se desfășoară astfel: **Împărțire → Licitație → Declararea tromfului →
(draft, dacă e cazul) → se joacă toate levatele → punctare.**

---

## 3. Licitația

După împărțire, jucătorii licitează pentru dreptul de a numi tromful și de a-și
asuma un **contract** — promisiunea de a strânge un anumit număr de puncte de
victorie în runda respectivă.

### Cum funcționează o licitație

- O licitație este un număr întreg de la **1 la 6** (6 fiind plafonul configurat),
  sau **PAS**.
- Licitația parcurge masa **o singură dată, în sensul acelor de ceasornic**,
  începând cu cel care deschide runda. Fiecare loc acționează **exact o dată**:
  fie dă pas, fie anunță un număr **mai mare decât licitația maximă curentă**.
  Cea mai mare licitație câștigă și devine contractul.
- Cel care deschide se rotește în fiecare rundă (runda 1 deschide la locul 0,
  runda 2 la locul 1 și așa mai departe), ca niciun loc să nu păstreze avantajul
  deschiderii.

### Dacă toți dau pas — forțarea cu 1

Dacă toate locurile dau pas, **ultimul loc care a dat pas** este forțat într-un
contract de **1** și trebuie să-l joace până la capăt.

### Ce înseamnă un contract (regula celor 33 de puncte)

O licitație de **S** este promisiunea de a strânge cel puțin **S puncte de
victorie** în runda respectivă, unde punctele de victorie se obțin în blocuri de
**33 de puncte de carte**:

> **puncte de victorie obținute = (puncte de carte câștigate + bonusuri din
> anunțări) ÷ 33**, rotunjit în jos.

Deci 0–32 puncte = 0 PV, 33–65 = 1 PV, 66–98 = 2 PV, … până la 6 PV pentru 198+
din cele 200 de puncte obtenabile într-o rundă (120 puncte de carte + până la 80
din anunțări). Ca să ai o șansă reală la un contract mare îți trebuie anunțări
(§7).

---

## 4. Declararea tromfului

Câștigătorul licitației **alege culoarea tromf** pentru rundă, înainte să se joace
vreo carte. Tromful este public și fix pe toată durata rundei.

---

## 5. Jocul unei levate

Câștigătorul licitației deschide prima levată. La fiecare levată, fiecare jucător
pune o carte, în sensul acelor de ceasornic; câștigătorul ia toate cărțile din ea
(pentru punctele câștigate) și deschide levata următoare.

### Cine câștigă o levată

- Dacă s-a jucat **vreun tromf**, câștigă **tromful de cea mai mare putere** —
  tromful bate orice carte care nu e tromf, indiferent de culoarea cerută.
- Altfel, câștigă **cartea de cea mai mare putere din culoarea cerută**. Cărțile
  de altă culoare, care nu sunt tromf, nu pot câștiga; sunt simple descărcări.

(Ordinea puterii în cadrul unei culori: As > Zece > Patru > Trei > Doi > Nouă,
din §1.)

### Ce ai voie să joci

Obligațiile, în ordinea priorității:

1. **Deschiderea trebuie să fie tromf.** La prima carte din rundă, câștigătorul
   licitației trebuie să deschidă cu o carte de tromf. (Doar atunci — orice
   deschidere ulterioară este liberă.)
2. **Răspunzi la culoare.** Dacă nu ești cel care deschide și ai în mână măcar o
   carte din culoarea cerută, trebuie să joci culoarea cerută.
3. **Pui tromf dacă nu poți răspunde.** Dacă nu poți răspunde la culoarea cerută
   dar ai tromf, trebuie să joci un tromf. Dacă nu ai nici culoarea cerută, nici
   tromf, poți juca orice (o descărcare).
4. **Deschiderea cu anunțare.** Dacă deschizi *și* anunți o căsătorie în tura
   respectivă, deschiderea trebuie să fie Treiul sau Patrul culorii anunțate (§7).

### Regulă opțională: „trebuie să întreci" (suprasolicitarea)

O regulă opțională, comutabilă din meniu (`MustRaiseWhenFollowing`, **dezactivată
implicit**):

- Când e activă, nu trebuie doar să urmezi culoarea disputată — trebuie să joci o
  carte **mai puternică decât cea mai puternică carte din acea culoare deja pe
  masă**, dacă ai una.
- Se aplică oricărei culori este disputată: de obicei „bate cea mai mare carte din
  culoarea cerută", iar când ești obligat să pui tromf, „supra-tromfează cel mai
  mare tromf de pe masă".
- Dacă nu o poți întrece, cerința este ridicată pentru acea jucare (poți juca
  orice carte din culoarea disputată).

### Faza de tras (doar 1v1)

La 1v1 există un teanc de tras, cu fața în jos. **Cât timp teancul mai are cărți,
obligațiile de răspuns la culoare și de tromf sunt suspendate** — poți juca orice
carte dorești (cu excepția regulilor privind deschiderea cu tromf și deschiderea
cu anunțare, care se aplică în continuare). După fiecare levată, fiecare jucător
trage câte o carte (întâi câștigătorul levatei) ca să ajungă din nou la 8. Odată
teancul epuizat, obligațiile normale de răspuns la culoare / tromf (§5, regulile
1–3) intră în vigoare pentru levatele rămase.

---

## 6. Draftul (2v2 Draft și 1v1v1)

În cele două moduri cu „dezvăluire & draft", după declararea tromfului cărțile
rămase sunt întoarse **cu fața în sus** în mijloc (informație publică). Apoi,
începând cu **câștigătorul licitației** și continuând în sensul acelor de
ceasornic, fiecare jucător **draftează exact o carte** în mâna sa, până la
epuizarea cărților rămase (sunt exact atâtea cărți rămase câți jucători sunt).
Fiindcă tromful este deja cunoscut, draftul este o decizie reală — poți lua un
tromf mare sau o carte de puncte de care ai nevoie pentru contractul tău.

---

## 7. Anunțările (căsătoriile)

O **anunțare** (căsătorie) înseamnă să ai în mână **Treiul și Patrul de aceeași
culoare**. O anunți ca să câștigi puncte bonus.

- Anunți **doar când deschizi o levată**, deschizând cu Treiul *sau* Patrul acelei
  culori (motorul îți cere apoi ca deschiderea să fie una dintre cele două cărți
  — §5 regula 4).
- **Bonus: 40 de puncte** dacă anunțarea este în culoarea **tromf**, **20 de
  puncte** în rest.
- Bonusul se adaugă la totalul de puncte al taberei tale pentru rundă, deci
  contează la îndeplinirea contractului (este inclus în calculul ÷33 al punctelor
  de victorie).
- La **deschiderea rundei**, întrucât deschiderea trebuie să fie tromf, acolo se
  poate anunța doar o **căsătorie în tromf**.

---

## 8. Punctarea unei runde

La finalul unei runde (toate mâinile goale), fiecare tabără își transformă
punctele strânse în puncte de victorie și își ajustează scorul partidei.

Pentru fiecare echipă/jucător, fie **obținut = (puncte de carte câștigate +
bonusuri din anunțări) ÷ 33** (rotunjit în jos, §3):

- **Taberele care nu au licitat** adună întotdeauna punctele de victorie
  `obținut`.
- **Tabăra care a licitat:**
  - Dacă `obținut ≥ licitație` — contract **îndeplinit** — adună `obținut`.
  - Dacă `obținut < licitație` — contract **ratat** — **scade valoarea
    licitației** (nu cât a obținut). Supralicitarea este pedepsită.

Exemplu rezolvat (licitație = 3):
- Licitantul câștigă 140 de puncte → obținut = 140÷33 = 4 ≥ 3 → **+4**.
- Licitantul câștigă 90 de puncte → obținut = 90÷33 = 2 < 3 → contract ratat →
  **−3**.
- Un adversar care nu a licitat și a strâns 34 de puncte → obținut = 1 → **+1**.
- Un adversar care nu a licitat și a strâns 25 de puncte → obținut = 0 → **+0**.

La 2v2, punctele coechipierilor sunt adunate într-un singur total de echipă
înainte de ÷33.

---

## 9. Câștigarea partidei

Rundele se repetă până la finalul partidei.

- Partida se încheie când **tabăra din frunte atinge scorul-țintă (11) ȘI conduce
  față de următoarea clasată cu cel puțin 2 puncte**.
- Dacă liderul este la sau peste 11 dar conduce doar cu 1, jocul continuă până
  când cineva deschide o diferență de 2 puncte, la sau peste țintă.

> **Regulă a casei (țintă și diferență).** Folosim o țintă de **11** cu cerința
> unei **conduceri clare de 2 puncte**.

---

## Anexă — referință rapidă

**Putere (forța la levată), de la mare la mic:** As, Zece, Patru, Trei, Doi, Nouă
**Puncte:** As 11, Zece 10, Patru 4, Trei 3, Doi 2, Nouă 0 (total pachet 120)
**Interval licitație:** 1–6 · **Punct de victorie:** la fiecare 33 de puncte · **Țintă partidă:** 11 (câștig la +2)
**Anunțare:** 3+4 de aceeași culoare · +40 tromf / +20 în rest
**Câștigătorul levatei:** cel mai mare tromf, altfel cea mai mare carte din culoarea cerută
**Obligație la jucare:** deschidere cu tromf → răspunzi la culoare → tromf dacă ești fără culoarea cerută → (opțional) trebuie să întreci
