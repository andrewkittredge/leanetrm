// What a refused API request says to the person, by its path and the refusal's code: the backend's own message where a page shows it
// as given, and otherwise the words the workbench gives that code. The main page and the pop-out Blotter say a refusal alike.
import { entryRanges } from "./ai-settings.js";
import { agentRefusal } from "./agent-settings.js";
import { scheduleErrorMessage } from "./shortcut-view.js";
import { requestRefusal } from "./request-refusal.js";

/** The error a refused response raises, with its code. `hosted` names the private pilot, whose people have accounts, not demo users. */
export async function apiRefusal(
  path: string,
  response: Response,
  hosted: boolean,
): Promise<Error> {
  const error = await response.json().catch(() => ({ code: "request_failed" }));
  return refusal(path, error, hosted, response.status);
}
/** A terminal business refusal on the read stream has the same wording, without an HTTP status. */
export function readRefusal(
  path: string,
  error: { code: string; message: string },
  hosted: boolean,
): Error {
  return refusal(path, error, hosted);
}
function refusal(
  path: string,
  error: { code: string; message?: string; [key: string]: unknown },
  hosted: boolean,
  status?: number,
): Error {
  // A server failure cannot confirm that a business command was rejected. Keep
  // its diagnostic wording, but do not expose a definite-refusal recovery code.
  const code = status !== undefined && status >= 500 ? undefined : error.code;
  if (path.startsWith("crude/") && error.code === "clock_reference")
    return Object.assign(
      Error(
        "The selected reference revision has no valid published clock rules for this selection. Ask the workspace administrator to publish a complete reference revision, then select it and review the dates again.",
      ),
      { code, status, details: error },
    );
  if (code?.startsWith("desk_"))
    return Object.assign(
      Error(error.message ?? "The desk refused the request."),
      { code, status, details: error },
    );
  if (path.startsWith("swaps/settlement/"))
    return Object.assign(
      Error(error.message ?? "The settlement operation was refused."),
      { code, status },
    );
  if (path.startsWith("ppa/"))
    return Object.assign(Error(requestRefusal(error)), {
      code,
      status,
      details: error,
    });
  const messages: Record<string, string> = {
    index_fixing_convention_missing:
      "This index has no qualified fixing schedule for the selected observations. Its reference rules must be configured before this swap can be priced.",
    index_fixing_missing:
      "A published index fixing is required but is missing from the selected market inputs. Load the fixing and select a complete market context.",
    index_fixing_definition:
      "The fixing schedule does not match the exact index, price units or source definition.",
    swap_fixing_read_only:
      "Fixing dates come from the selected index convention and cannot be entered manually.",
    reference_edit:
      "Choose a reference row and complete its supported display fields. Financial terms are read-only.",
    reference_conflict:
      "This reference version changed. Reload before editing or reconcile the retained request.",
    reference_limit:
      "This reference catalog exceeds the supported metadata authoring limits.",
    reference_economic_change:
      "The saved version changes financial terms and cannot be applied as a display update.",
    reference_outcome_unknown:
      "The save outcome is unconfirmed. Inspect versions or retry the retained original request.",
    curve_not_selected:
      "This curve is not covered by the selected close. Choose an available calendar date.",
    missing_curve_view:
      "This curve has no configured close for the selected date. Choose an available calendar date.",
    missing_observation:
      "A price or discount rate this calculation needs has no saved value at this close. Choose another available date or load the missing market data.",
    recipe_definition:
      "Complete every required operation setting and connect each node to the curve output with compatible inputs.",
    recipe_input:
      "The selected dates or contracts do not have complete valid observations. Check the source and date window.",
    recipe_transform:
      "This saved curve uses an operation that is unavailable in the connected engine. Recreate it with supported graph operations.",
    recipe_formula:
      "Use quoted parameters, connected @node inputs and typed JSON contract mappings.",
    custom_curve_definition:
      "Complete the curve operations, connections and required settings. Check the selected sources and date coverage.",
    custom_curve_conflict:
      "This curve changed or the code is already used. Reload the library before editing.",
    custom_curve_coverage:
      "The selected dates or contracts do not have complete observations. Choose a covered window or load the required prices.",
    custom_curve_operator:
      "This curve uses an unsupported operation or incompatible input connection.",
    custom_curve_source:
      "Choose an available curve from the selected market context.",
    custom_curve_limit:
      "This curve exceeds the supported graph or history bounds.",
    futures_execution_policy:
      "Trading eligibility is missing, ambiguous or inconsistent with its source. A maintainer must qualify this contract before it can be priced.",
    unit_catalog:
      "The configured unit catalog is unavailable at this effective date or knowledge cutoff.",
    reference_catalog:
      "The configured reference catalog is unavailable in this context.",
    reference_page:
      "Choose an available category and valid page or search text.",
    clock_tzdb:
      "The installed time-zone rules differ from the product clock’s declared release, or cannot be verified. Calculations are blocked until they match.",
    clock_rule:
      "This product’s market clock is incomplete or unknown in reference data.",
    power_calendar:
      "The settlement index calendar does not cover this whole delivery period.",
    power_index:
      "This curve needs a single settlement index with matching commodity, currency and unit.",
    tou_definition:
      "Supply a lowercase code, a name, a market clock and an ordered peak window.",
    tou_conflict:
      "This TOU product changed or its code is already used. Reload before editing.",
    clock_reference:
      "Choose a market clock from this workspace’s reference data.",
    calendar_reference:
      "Choose a business calendar from this workspace’s reference data.",
    calendar_binding: "Choose a reference calendar, not a typed one.",
    futures_revision_conflict:
      "This trade changed. Reload the current revision before amending.",
    futures_amendment:
      "Supply an explicit amendment reason and use the selected working As of time.",
    futures_no_change:
      "Change a supported booking term before previewing an amendment.",
    futures_trade: "The trade revision is unavailable in this context.",
    historical_read_only:
      "This historical view is read-only. Return to working data before booking or amending.",
    risk_stress:
      "Choose signed nonzero curve-coordinate shifts using the supported additive convention, with at most sixteen nested stresses.",
    scenario_target:
      "Choose an available exact curve, contract or point target; overlapping shifts belong in separate nested layers.",
    scenario_coordinate:
      "Choose a primitive quote for input shocks or a computed point for output shifts. Frozen observations cannot be shocked.",
    scenario_bucket:
      "Choose an ordered delivery window whose boundaries do not split a contract or computed point.",
    scenario_shift:
      "Choose an offered quote or output target, its exact unit and a valid signed shift within the supported nesting limit.",
    risk_context: "Select the shared financial context before running risk.",
    risk_job_context:
      "Queue the exact retained financial context with a stable request identity.",
    risk_job_conflict:
      "This request identity belongs to different risk inputs. Inspect the retained job before submitting a new request.",
    risk_job_run:
      "The parts of this run do not agree: every part of a run is queued once, at one retained context, with one part count. Queue the run again.",
    risk_job_outcome_unknown:
      "The job submission outcome is unknown. Reconcile the retained submission to retry the same request safely.",
    risk_engine_version:
      "This retained job requires its original managed engine version.",
    risk_timeout:
      "The risk job exceeded its configured calculation time limit.",
    risk_input_timeout:
      "The retained risk inputs could not be loaded within the configured time limit.",
    risk_result_limit:
      "The risk result exceeds the retained report size limit. Narrow the selected books or request book totals.",
    risk_bump:
      "Enter a positive absolute bump and choose distinct supported scenario targets.",
    risk_factor:
      "Choose an available quote or computed-output target in this market context.",
    risk_position: "Choose books containing live supported holdings.",
    risk_policy: "Choose the supported exact repricing policy.",
    risk_convention:
      "Choose the supported repricing convention for this risk operation.",
    portfolio_policy:
      "Refresh the risk catalog to select its complete supported pricing policies.",
    portfolio_context:
      "Select a complete retained financial context covering the held instruments and their market inputs.",
    swap_risk_model:
      "A held swap requires market inputs that are unavailable in this exact financial context.",
    precision_loss:
      "An exact result needs more precision. For a conversion, choose explicit final rounding; no value was rounded automatically.",
    price_domain:
      "A base or shocked price is outside the contract’s allowed price range.",
    table_view_conflict:
      "This saved view changed in another session. Use Reload views before saving or deleting it.",
    table_view:
      "Choose a valid named layout; at most twenty views can be saved per table.",
    blotter_view:
      "Choose available books and explicit pivot dimensions/measures. Lots require dated-contract grouping.",
    power_historical:
      "Return to current inputs to use the unsaved power example. Historical clock publication is not supported yet.",
    power_units: "This example needs an outright curve quoted per MWh.",
    settlement_coverage:
      "The selected mask has no intervals or the fixing coverage is incomplete.",
    power_input: "Complete the product, units and classification choices.",
    access_denied: hosted
      ? "Your account does not have permission for that operation."
      : "This demo user can’t make that change. You can switch users in Profile → Preview access.",
    revision_conflict:
      "This price has already changed. Refresh and choose the version you want in Price changes.",
    mutation_outcome_unknown:
      "We could not confirm whether your change was saved. Refresh and check the saved changes before saving again.",
    numeric_format:
      "Enter a number with no commas or spaces, using up to 18 decimal places.",
    missing_value: "Enter a new value before saving.",
    definition_rejected:
      "This value does not meet the contract’s price rules. Check the allowed range and settlement increment in Reference data.",
    snapshot_missing: "Choose an available market date.",
    request_token: "Please refresh the page before making this change.",
    request_cancelled: "This took too long. Please refresh and try again.",
    admin_conflict:
      "This account changed or the login name is already registered. Refresh accounts before editing.",
    last_administrator:
      "Keep at least one current administrator in this workspace.",
    self_access_change:
      "Another administrator must remove your administrative access.",
    admin_input: "Enter a name, login, identity kind and explicit roles.",
    admin_limit: "This preview has reached its account limit.",
    administration_outcome_unknown:
      "We could not confirm the change. Check accounts and recent access changes, then retry the retained request if necessary.",
    model_admin_input: entryRanges,
    model_admin_conflict:
      "This provider or model changed, the model already exists, its current state does not allow the change, or the request identity was used for a different change. Refresh AI settings before trying again.",
    model_admin_outcome_unknown:
      "We could not confirm the change. Check the current AI settings and recent changes, then retry the retained request if necessary.",
    model_identifier_invalid:
      "Enter the vendor’s model identifier: up to 128 letters, digits, dots, underscores or hyphens, starting with a letter or digit.",
    currency_unavailable:
      "Choose a currency of a sealed reference revision that your roles can currently read.",
    model_unqualified:
      "Enable a model once its capabilities are recorded under the usage mapping its vendor’s adapter applies.",
    model_provider_unqualified:
      "The provider is not qualified: this release must confirm its usage mapping, and its current key and terms must be attested.",
    model_provider_disabled:
      "The model’s provider is disabled. Enable the provider first.",
    model_mapping_unconfirmed:
      "Record capabilities once this release confirms a usage mapping for the model’s vendor.",
    model_unpriced: "The model needs a rate set in force now.",
    model_changed:
      "The model’s capability version changed. Refresh AI settings and choose the version listed now.",
    model_disabled:
      "The model is disabled. Enable it before an agent version names it.",
    model_limit_exceeded:
      "Ask for no more output tokens per call than the model version allows.",
    grant_duration_exceeded:
      "The grant is longer than the limit stated with it.",
    instructions_too_long:
      "The instructions are longer than the limit stated with them.",
    agent_retired: "This agent is retired and can no longer change.",
    parameter_required:
      "Choose one of the reasoning efforts the model’s capability version records.",
    test_in_progress:
      "This test has no recorded outcome yet. Retry the retained request to read it once it is recorded.",
    report_zone_invalid:
      "Choose a time zone the preview’s database knows, named exactly as it names it.",
    report_range_invalid:
      "Enter a From date before the To date, each written yyyy-MM-dd, no further apart than the Usage tab states.",
    agent_runtime_unavailable:
      "Tests run only while this process holds the agent worker, which another process may hold or whose connection was lost. Try again shortly.",
    credential_unavailable:
      "Key storage is unavailable here, so no key can be saved or opened. Its key files are missing or unreadable: ask whoever runs this installation to restore them.",
    agent_managed:
      "Agents can’t be created or changed here, and only agents hold the agent reader role.",
    numeric_range: "A number is too large: its magnitude must be below 10^24.",
    interval_series_resolution: "Choose a 5, 15, 30 or 60 minute resolution.",
    interval_series_empty: "Add at least one value to import.",
    interval_series_size:
      "A revision holds at most 200,000 intervals, so split a larger import into several smaller ones.",
    interval_series_instant:
      "Write each start as a UTC instant, for example 2027-01-01T05:00:00Z, within the years 2000 to 2099.",
    interval_series_grid:
      "Every start must be where one of the series’ intervals starts on its market clock, and From and To may not fall inside a stored interval.",
    interval_series_overlap:
      "Intervals within one import cannot overlap or repeat.",
    interval_series_historical:
      "Return to working data to edit or read interval series, then use Known at on this page to see earlier knowledge.",
    interval_curve_historical:
      "Return to working data to read interval curves; their TOU and shape inputs are current definitions.",
    interval_curve_window:
      "Choose From and To on the curve’s interval grid, at most 35,136 intervals apart.",
    interval_curve_cutoff:
      "Choose Known at for a shaped curve or when resolving actuals.",
    interval_contract:
      "Choose a curve whose constituents are exact delivery intervals on its market clock.",
    interval_block:
      "A block curve must be date-only and bound to a published TOU peak window, or cover all hours.",
    interval_block_partition:
      "The curve’s block marks must cover every interval in this window exactly once. Choose a window inside its marked months.",
    interval_block_coverage:
      "No block of the curve covers part of this window. Choose a window inside its marked months.",
    interval_shape:
      "The shape cannot calibrate a block: multiplicative factors need a positive weighted mean under the supported method.",
    interval_shape_coverage:
      "The shape has no value for an interval of a block this window touches at the chosen Known at. Choose a later Known at or complete the shape.",
    interval_actual:
      "This curve has no collected actual-price source and due rule, or its collected prices do not match its intervals.",
    interval_actual_missing:
      "A delivered interval’s actual price is due but was not collected by the chosen Known at.",
    interval_aggregate:
      "Aggregate resolved prices over whole local hours or operating days, with From and To on their boundaries.",
    interval_curve_coverage:
      "The curve has no interval for part of this window. Choose From and To within its intervals.",
    interval_delivered:
      "This window includes intervals delivered by the market date. Choose Resolve to price them from collected actuals.",
    interval_series_conflict:
      "This request was already used for a different change, so start a new request.",
    interval_series_revision_conflict:
      "Someone else saved this series first, so reload it and apply your change again.",
    interval_series_values:
      "Check the values: each must be a plain decimal with at most 18 decimal places inside the series’ allowed range, and no interval may overlap a stored one that starts at a different time.",
    interval_series_window:
      "Choose a From before To spanning at most 35,136 intervals and 100,000 changes, with a Known at no later than now.",
    interval_series_code:
      "Choose an unused code that starts with a lowercase letter and uses lowercase letters, digits, underscores, dots or hyphens.",
    interval_series_definition:
      "Name the series in 1 to 80 characters without leading or trailing spaces, and choose a kind, specification and clock that belong together in this workspace’s reference data.",
    interval_series_request:
      "This request has no identity, so refresh the page and try again.",
    interval_series_reason:
      "Give a reason of 1 to 500 characters that is not blank.",
    interval_series_outcome_unknown:
      "We could not confirm whether the save completed, so retry the original request to recover its receipt or check the change log first.",
    request_too_large:
      "The request is too large for this operation; for an import, split it into smaller ones.",
    overlay_parameter:
      "Choose a known overlay with a whole-number window from 2 to 250, and at most four overlays.",
    overlay_input:
      "The chart overlays need an ordered price history of at most 35,136 points with plain decimal values.",
    history_conflict:
      "Different prices remain at one instant under the cutoff policy. Choose Exact closes or one version to read this history.",
    power_period_interval:
      "A stored delivery price is not an interval of these operating days under the source’s market clock, so the read was refused.",
    power_period:
      "Choose operating dates written yyyy-MM-dd that span 1 to 366 days within 2000 to 2099, and a day inside the contract’s delivery period when settling.",
    custom_curve_mixed_units:
      "The preview mixes output units, so no single unit describes it. Give the outputs one unit.",
    dashboard_layout:
      "The dashboard layout is not valid. Dates, authority and market figures cannot be saved in a layout.",
    dashboard_layout_conflict:
      "This dashboard changed in another session. Reload it before saving.",
    dashboard_request_conflict:
      "This request id already saved a different dashboard. Reload before saving again.",
  };
  return Object.assign(
    Error(
      agentRefusal(error) ??
        scheduleErrorMessage(error.code) ??
        messages[error.code] ??
        requestRefusal(error),
    ),
    { code, status, details: error },
  );
}
