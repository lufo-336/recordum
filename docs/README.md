# Documenti

| Che cosa cerchi | Dove |
|---|---|
| Dove siamo e che cosa viene dopo | `ROADMAP.md` |
| Perché esiste Recordum, le parole dell'interfaccia | `PRODUCT.md`, `GLOSSARY.md` |
| **Com'è fatta oggi una parte dell'app** | `manuali/` (per ora: `creatore.md`) |
| Come stanno insieme i progetti, i formati dei file, i plugin | `ARCHITECTURE.md`, `formats/`, `plugin-api.md` |
| Difetti aperti; prove a schermo | `phase-4-issues.md`; `CHECKLIST.md` |
| Piani ancora aperti e spec ancora valide | `superpowers/plans/`, `superpowers/specs/` |

**Archivio.** Il 2026-12-30 i piani chiusi, le spec superate, i verbali, le voci chiuse del tracker e i PNG delle revisioni sono usciti dal ramo di
lavoro. Stanno interi nel tag `archivio-docs-2026-12-30`. Un documento citato che qui non c'è si legge da lì:

```bash
git ls-tree -r --name-only archivio-docs-2026-12-30 docs | grep <nome>
git show archivio-docs-2026-12-30:<percorso>
```

L'archivio dice come ci si è arrivati, non com'è adesso: per quello valgono il codice e i manuali.

**Regola**: un piano chiuso si toglie nello stesso commit che chiude il lavoro (resta nella storia git); quello che serve ancora passa nel manuale
di quella parte.
