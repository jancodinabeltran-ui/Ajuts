# Cercador d'ajuts i concursos

Pàgina web que cada matí cerca ajuts, concursos i contractes públics a fonts oficials i publica el resultat.

## Posada en marxa

1. A GitHub, crea un repositori **públic** que es digui `ajuts` i marca **Add a README file**.
2. A **Settings > Pages > Source**, tria **GitHub Actions**.
3. Descomprimeix el ZIP al PC. Al repositori, prem **Add file > Upload files** i arrossega-hi **tot el contingut** de la carpeta, inclosa `.github`. Prem **Commit changes**.
4. A la pestanya **Actions** veuràs la primera cerca en marxa. Tarda uns minuts.
5. Quan surti en verd, els enllaços són:
   - `https://USUARI.github.io/ajuts/vall-fosca/`
   - `https://USUARI.github.io/ajuts/barcelona/`

Si la carpeta `.github` no s'ha pujat, crea el fitxer a mà: **Add file > Create new file**, amb el nom `.github/workflows/cerca.yml`, i enganxa-hi el contingut.

## Manteniment

- **Fer una cerca ara:** Actions > Cerca diaria > Run workflow.
- **Canviar paraules, municipis o recursos:** edita `config.json` a GitHub. En desar-lo es torna a fer la cerca.
- **Afegir una pàgina per a algú altre:** afegeix-la a `pagines`, dins de `config.json`. El repositori és públic: no hi posis noms ni dades de persones.
- **Si una cerca falla,** GitHub avisa per correu i la pàgina continua mostrant l'última que va anar bé.

## Contingut

- `config.json`: fonts, paraules, llocs i enllaços
- `plantilla/`: la pàgina i les icones
- `cercador/`: el programa que fa la cerca (C#, .NET 8)
- `.github/workflows/cerca.yml`: la tasca diària
- `dades/`: es crea sola; recorda quin dia va sortir cada convocatòria
