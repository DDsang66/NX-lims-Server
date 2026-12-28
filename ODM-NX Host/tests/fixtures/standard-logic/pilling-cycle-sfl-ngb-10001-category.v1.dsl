ruleset version "1.0.0" schemaVersion "1.0"

rule R-PILLING-WOVEN-2000 priority 10 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName == "Woven Package"
then {
  PillingCycle = 2000
}

rule R-PILLING-PLANT-MAJORITY-14400 priority 20 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    plantPct > 0 and plantPct >= animalPct and plantPct >= syntheticPct
  )
then {
  PillingCycle = 14400
}

rule R-PILLING-ANIMAL-MAJORITY-7200 priority 30 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    animalPct > 0 and animalPct >= plantPct and animalPct >= syntheticPct
  )
then {
  PillingCycle = 7200
}

rule R-PILLING-SYNTHETIC-MAJORITY-10800 priority 40 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    syntheticPct > 0 and syntheticPct >= plantPct and syntheticPct >= animalPct
  )
then {
  PillingCycle = 10800
}
