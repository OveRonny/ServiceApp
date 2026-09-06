# Oppskrifter og matplan

- `/food-recipes`: Opprett, rediger og slett familiens oppskrifter. Koble ingredienser til produkter i familiens matlager. Ukoblede ingredienser vises som manglende til koblingen er valgt.
- `/food-meal-plan`: Planlegg måltider per dag og antall porsjoner. Tabellen summerer hele ukas behov før tilgjengelig lager trekkes fra.
- Gram/kilo og milliliter/desiliter/liter omregnes. Pakker og stykk omregnes ikke til vekt eller volum. Ulike enheter markeres for manuell kontroll.
- Planlegging reserverer eller trekker ikke varer fra lageret. Lageruttak gjøres i eksisterende matlager. Bruk «Oppdater lagerstatus» for ferske tall.
- Migreringen `AddRecipesAndMealPlan` kjøres av serverens eksisterende migreringsrutine ved oppstart. Den legger til tre tabeller og beholder eksisterende lagerdata.

Kjør kontrollene med:

```
dotnet run --project tests/MealPlanningChecks/MealPlanningChecks.csproj -c MealPlanningCheck
```

Kontrollene dekker porsjoner, felles ingredienser i flere måltider, enhetskonvertering, manglende kobling, slettet lagerpost, og familieavgrensning i generert SQL. De endrer ingen database og dekker ikke nettleserflyten.
