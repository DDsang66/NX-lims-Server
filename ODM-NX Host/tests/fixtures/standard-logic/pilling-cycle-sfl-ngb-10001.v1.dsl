ruleset version "1.0.0" schemaVersion "1.0"

rule R-PILLING-WOVEN-2000 priority 10 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName == "Woven Package"
then {
  PillingCycle = 2000
}

rule R-PILLING-ANIMAL-7200 priority 20 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and any(FiberContent, f => f.Name in ["Wool", "Cashmere", "Mohair", "Alpaca", "Angora", "Silk"])
then {
  PillingCycle = 7200
}

rule R-PILLING-PLANT-14400 priority 30 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and sum(map(filter(FiberContent, f => f.Name in ["Cotton", "Ramie", "Linen", "Hemp", "Jute", "Flax"]), f => f.Percent)) > 50
then {
  PillingCycle = 14400
}

rule R-PILLING-SYNTHETIC-10800 priority 40 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and sum(map(filter(FiberContent, f => f.Name in ["Polyester", "Acrylic", "Polyamide", "Nylon", "Viscose", "Modal", "Lyocell", "Acetate", "Triacetate", "Elastane"]), f => f.Percent)) > 50
then {
  PillingCycle = 10800
}
