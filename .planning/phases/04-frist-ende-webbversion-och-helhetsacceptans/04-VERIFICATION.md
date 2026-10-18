---
phase: 04
status: human_needed
technical_status: passed
verified: 2026-10-18
---

# Fas 4: verifiering

Senaste tekniska uppföljning: webb 0.4.3, 36/36 enhetstester och 17/17 browserprov mot källa och extraherat paket. Avbrott under fyra startsteg och sen OPFS-städning passerar. Measure-ui och pakethashar är verifierade; aktuella gränser finns i docs/VERIFIERING-FAS-4.3.md. Paketets källcommit 5103cfe8290e19921865c43f5c11545a553f0315, ZIP 7903401A2BCB510C3BC8AB9C8714C544F608119C93B3652A201C02CAA1AA619C. Fysisk acceptans är fortfarande human_needed. Nedan bevaras tidigare 0.4.1-evidens.

WEB-01 är tekniskt verifierat för stödda browserfunktioner i webb 0.4.1. 20 enhetstester, 16 fullständiga browserprov, avkodad native export, OPFS/RAM/fel, automatisk femminutersgräns, resursprov och extraherat manifestbundet paket passerade. UI-01 är provat i båda teman och med tangentbord men behåller kravstatus för personlig acceptans. PERF-01 har separat browser/server-rapport; hela Chromium uppfyller inte ett verifierat mål under 100 MB.

Källcommit för paket: d1bcef7a3362ad0d4065db40aace16bd97d3882d; ZIP BFC160968EAE60A6726C06619551721CFEDCEE6E95824ABCECFB1B11AA6EBE25. 14 manifestfiler och 15 arkivposter matchar. Käll-, paket- och resursprov binder samma 13 produkt-/startfiler. Start/reuse/stop passerade. Senaste detaljer: docs/VERIFIERING-FAS-4.1.md; tidigare 0.4.0-evidens: docs/VERIFIERING-FAS-4.md. Quick 261018-jdy är complete. Ingen publik drift skapades.

Full fasacceptans är human_needed: verklig skärm/fönster/flik, ljudenheter/synk, DPI, Claude/Codex-inklistrning och egna browserkombinationer enligt 04-HUMAN-UAT.md. Simon valde tekniska kontroller först; dessa handprov har inte utförts. Tidigare fas 2/3-prov förblir öppna.
