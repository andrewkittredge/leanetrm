using OpenEtrm.Api;

// The suggested split and the allocated total of a gas payment are the backend's (D489): the panel only shows them.
internal static class GasPaymentSplitChecks
{
 public static void Run()
 {
  static string Show(IReadOnlyList<string>? split)=>split is null?"none":string.Join(",",split);
  // In proportion to held gas days, in whole minor units, the remainder on the last.
  Expect(Show(GasPaymentStore.SplitByDays("-410",2,[31,10])),"-310,-100","held-day proportions");
  Expect(Show(GasPaymentStore.SplitByDays("100",0,[1,1,1])),"33,33,34","remainder on the last");
  Expect(Show(GasPaymentStore.SplitByDays("-0.5",2,[1,1])),"-0.25,-0.25","fractional minor units");
  // An amount with more places than the currency, an occurrence without held days, no occurrence, or an occurrence that
  // would receive nothing has no suggestion: a zero allocation cannot be recorded.
  Expect(Show(GasPaymentStore.SplitByDays("-1.005",2,[1])),"none","more places than the currency");
  Expect(Show(GasPaymentStore.SplitByDays("-10",2,[0])),"none","no held days");
  Expect(Show(GasPaymentStore.SplitByDays("-10",2,[])),"none","no occurrence");
  Expect(Show(GasPaymentStore.SplitByDays("-0.01",2,[31,10])),"none","a share of nothing");
  Expect(Show(GasPaymentStore.SplitByDays("1e3",2,[1])),"none","not a decimal");
  Expect(Show(GasPaymentStore.SplitByDays("10\n",2,[1])),"none","a trailing line break");
  // The allocated total is exact in the currency's minor units, or refused when an allocation is not.
  Expect(GasPaymentStore.Allocated(["-300","-110.5"],2)??"none","-410.5","exact total");
  Expect(GasPaymentStore.Allocated(["123456789012345678901234","0.01"],2)??"none","123456789012345678901234.01","digits beyond a double");
  Expect(GasPaymentStore.Allocated(["-1.005"],2)??"none","none","an allocation finer than the currency");
  Expect(GasPaymentStore.Allocated(["-1\n"],2)??"none","none","an allocation with a trailing line break");
  Console.WriteLine("PASS gas payment split and allocated total: held-day proportions in whole minor units, the remainder on the last, and no suggestion it cannot divide");
 }
 static void Expect(string actual,string expected,string what){if(actual!=expected)throw new Exception($"Gas payment split, {what}: expected {expected}, got {actual}.");}
}
