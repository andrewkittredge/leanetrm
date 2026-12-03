using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;

// Increment 1 (D512): versioned volatility surface definitions and dated absolute default shocks.
internal static class VolSurfaceDefinitionChecks
{
    internal static void Run()
    {
        static ExactDecimal N(string value) => ExactDecimal.Parse(value);
        static void Equal(string expected, ExactDecimal actual)
        {
            if (actual != N(expected)) throw new Exception($"Expected {expected}, received {actual}.");
        }
        static void Refused(string code, Action action)
        {
            try { action(); }
            catch (MarketDataException error) when (error.Code == code) { return; }
            catch (MarketDataException error) { throw new Exception($"Expected '{code}', received '{error.Code}': {error.Message}"); }
            throw new Exception($"Expected refusal '{code}', but operation succeeded.");
        }

        // Absolute volatility default shock: exact positive annualized decimal below 1.0 (100 vol points),
        // admitting an exact half step for central half/nominal/double finite differences.
        var onePoint = new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.01");
        Equal("0.01", onePoint.Size());
        Equal("0.005", new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.0050").Size());
        if (new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.0100").Normalize() != onePoint)
            throw new Exception("An absolute shock default must normalize to canonical decimal text.");
        Equal("0.000000000000000002", new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.000000000000000002").Size());
        Equal("0.999999999999999998", new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.999999999999999998").Size());

        // Refusals: zero, negative, >= 1, odd 18th-place decimal (no exact half), scientific notation, unimplemented bases.
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "-0.01").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "1").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "1.5").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.000000000000000001").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "1e-2").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, null).Normalize());
        // Relative volatility default shock (Increment 4 / D516): exact positive fractional shock below 0.5 (50%) with exact half step.
        var fivePct = new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.05");
        Equal("0.05", fivePct.Size());
        if (new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.0500").Normalize() != fivePct)
            throw new Exception("A relative shock default must normalize to canonical decimal text.");
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.5").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault("trading_ticks", "0.01").Normalize());

        // Owner identity bounds mirror curve definition versions (1..64).
        var owner = new VolSurfaceShockOwner(Guid.NewGuid(), Guid.NewGuid(), 1);
        owner.RequireValid();
        Refused("vol_surface_shock_owner", () => new VolSurfaceShockOwner(Guid.Empty, Guid.NewGuid(), 1).RequireValid());
        Refused("vol_surface_shock_owner", () => new VolSurfaceShockOwner(Guid.NewGuid(), Guid.Empty, 1).RequireValid());
        Refused("vol_surface_shock_owner", () => new VolSurfaceShockOwner(Guid.NewGuid(), Guid.NewGuid(), 0).RequireValid());
        Refused("vol_surface_shock_owner", () => new VolSurfaceShockOwner(Guid.NewGuid(), Guid.NewGuid(), 65).RequireValid());

        // Surface definition draft validation: code format, trimmed name, known vol model, and exact exercise-style solver parity.
        var american = VolSurfaceDefinitions.Validate(
            new("nymex_on_quad", "  NYMEX ON Quadratic  ", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein),
            FuturesOptionTerms.American);
        if (american.Name != "NYMEX ON Quadratic" || american.SolverPolicy != OptionNumericalPolicies.CoxRossRubinstein)
            throw new Exception("Validated American definition must retain normalized name and CRR solver policy.");

        var european = VolSurfaceDefinitions.Validate(
            new("euro_opt_quad", "European Option Quadratic", "EO", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.Black76),
            FuturesOptionTerms.European);
        if (european.SolverPolicy != OptionNumericalPolicies.Black76)
            throw new Exception("Validated European definition must retain Black-76 solver policy.");

        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("BadCode", "Name", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein), FuturesOptionTerms.American));
        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "   ", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein), FuturesOptionTerms.American));
        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("valid_code", new string('a', 81), "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein), FuturesOptionTerms.American));
        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "Name", "", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein), FuturesOptionTerms.American));
        Refused("vol_model_unknown", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "Name", "ON", "svi_raw_v1", OptionNumericalPolicies.CoxRossRubinstein), FuturesOptionTerms.American));
        // Solver policy must match the product's exercise style exactly; Leisen-Reimer and cross-style policies refuse.
        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "Name", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.Black76), FuturesOptionTerms.American));
        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "Name", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.LeisenReimer), FuturesOptionTerms.American));
        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "Name", "EO", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein), FuturesOptionTerms.European));
        Refused("option_terms", () => VolSurfaceDefinitions.Validate(
            new("valid_code", "Name", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein), "bermudan"));

        // Closed JSON contracts reject unmapped fields.
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        try
        {
            JsonSerializer.Deserialize<VolSurfaceShockDefault>("""{"basis":"absolute","amount":"0.01","extra":1}""", json);
            throw new Exception("Unmapped member on VolSurfaceShockDefault must fail deserialization.");
        }
        catch (JsonException) { }

        Console.WriteLine("Vol surface definitions passed.");
    }
}
