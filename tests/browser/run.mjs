import {run as ephemeralContexts} from './ephemeral-contexts.mjs';
import {run as structuredTrading} from './structured-trading.mjs';
import {run as structuredPower} from './structured-power.mjs';
import {run as asyncWorkbench} from './async-workbench.mjs';
import {run as powerPublication} from './power-publication.mjs';
import {run as priceAuthoring} from './price-authoring.mjs';
import {run as curveMarks,gasMark} from './curve-marks.mjs';
import {run as curveObjects} from './curve-objects.mjs';
import {run as contractObservationCurve} from './contract-observation-curve.mjs';
import {run as contractPricingControls} from './contract-pricing-controls.mjs';
import {run as publicationControls} from './publication-controls.mjs';
import {run as priceAuthoringRecovery} from './price-authoring-recovery.mjs';
import {run as gasImbalance} from './gas-imbalance.mjs';
import {run as gasCharges} from './gas-charges.mjs';
import {run as gasSwing} from './gas-swing.mjs';
import {run as gasExercise} from './gas-exercise.mjs';
import {run as gasPricing} from './gas-pricing.mjs';
import {run as gasIndexed} from './gas-indexed.mjs';
import {run as gasAmendments} from './gas-amendments.mjs';
import {run as gasDeliveryQuantity} from './gas-delivery-quantity.mjs';
import {run as gasInTerm} from './gas-in-term.mjs';
import {run as gasOperations} from './gas-operations.mjs';
import {run as gasBilling} from './gas-billing.mjs';

import {run as physicalAssistant} from './physical-assistant.mjs';
import {run as physicalWorkspace} from './physical-workspace.mjs';
import {run as blotterUpdates} from './blotter-updates.mjs';
import {run as positionSchedules} from './position-schedules.mjs';
import {run as lazyReads} from './lazy-reads.mjs';
import {run as monteCarloRisk} from './monte-carlo-risk.mjs';
import {run as riskReport} from './risk-report.mjs';
import {run as gasBasisDemo} from './gas-basis-demo.mjs';
import {run as facilityQuantities} from './facility-quantities.mjs';
import {run as historicalRisk} from './historical-risk.mjs';
import {run as parametricRisk} from './parametric-risk.mjs';
import {run as operatingSettings} from './operating-settings.mjs';
import {run as factorHistory} from './factor-history.mjs';
import {run as crudeSetup} from './crude-setup.mjs';
import {run as riskWorkspace} from './risk-workspace.mjs';
import {run as blotterStreaming} from './blotter-streaming.mjs';
import {run as unifiedTrading} from './unified-trading.mjs';
import {run as physicalLng} from './physical-lng.mjs';
import {run as lngCertifiedCash} from './lng-certified-cash.mjs';
import {run as physicalCrude} from './physical-crude.mjs';
import {run as indexedCrude} from './indexed-crude.mjs';
import {run as physicalGas,runReferenceOnly as gasReferences} from './physical-gas.mjs';
import {run as dealTicket} from './deal-ticket.mjs';
import {run as demoInstruments} from './demo-instruments.mjs';
import {run as positionPopout} from './position-popout.mjs';
import {run as blotterPopout} from './blotter-popout.mjs';
import {run as factorSwaps} from './factor-swaps.mjs';
import {run as temporalBrowsing} from './temporal-browsing.mjs';
import {run as scheduledAuthoring} from './scheduled-authoring.mjs';
import {run as scheduledSwaps} from './scheduled-swaps.mjs';
import {run as swapNetting} from './swap-netting.mjs';
import {run as swapSettlement} from './swap-settlement.mjs';
import {run as ppa} from './ppa.mjs';
import {run as ppaComposed} from './ppa-composed.mjs';
import {run as ppaRelease} from './ppa-release.mjs';
import {run as ppaFollow} from './ppa-follow.mjs';
import {withOwnedBrowser} from './owned-browser.mjs';
import {run as profileDialog} from './profile-dialog.mjs';
import {run as administration} from './administration.mjs';
import {run as marketContext} from './market-context.mjs';
import {run as dateContext} from './date-context.mjs';
import {run as contextRecovery} from './context-recovery.mjs';
import {run as scheduleExamples} from './schedule-examples.mjs';
import {run as power} from './power.mjs';
import {checkProfileLifetime} from './profile-lifecycle.mjs';
import {run as futures} from './futures.mjs';
import {run as newTradePage} from './new-trade-page.mjs';
import {run as futuresAdmission} from './futures-admission.mjs';
import {run as futuresLoading} from './futures-loading.mjs';
import {run as tradeEditor} from './trade-editor.mjs';
import {run as swaps} from './swaps.mjs';
import {run as swapObservations} from './swap-observations.mjs';
import {run as tableInteractions} from './table-interactions.mjs';
import {run as blotterPlace} from './blotter-place.mjs';
import {run as blotterShell} from './blotter-shell.mjs';
import {run as blotterScope} from './blotter-scope.mjs';
import {run as blotterDetails} from './blotter-details.mjs';
import {run as blotterCloseOut,refusals as blotterCloseOutRefusals,adjustments as blotterAdjustments} from './blotter-close-out.mjs';
import {run as units} from './units.mjs';
import {run as parties} from './parties.mjs';
import {run as exchange} from './exchange.mjs';
import {run as futuresOptions} from './futures-options.mjs';
import {run as volSurfaces} from './vol-surfaces.mjs';
import {run as optionChains} from './options.mjs';
import {run as risk} from './risk.mjs';
import {run as riskCloses} from './risk-closes.mjs';
import {run as dashboard} from './dashboard.mjs';
import {run as jobs} from './jobs.mjs';
import {run as startupRequests} from './startup-requests.mjs';
import {run as marketNavigationRead} from './market-navigation.mjs';
import {run as curveRendering} from './curve-rendering.mjs';
import {run as marketsDesk,deliveryDesk} from './markets-desk.mjs';
import {run as startupAccess} from './startup-access.mjs';
import {run as reference} from './reference.mjs';
import {run as navigationCache} from './navigation-cache.mjs';
import {run as referenceEditor} from './reference-editor.mjs';
import {run as liveCalculation} from './live-calculation.mjs';
import {run as customCurves} from './custom-curves.mjs';
import {run as curveActivation} from './curve-activation.mjs';
import {run as curveComposition} from './curve-composition.mjs';
import {run as contractDates} from './contract-dates.mjs';
import {run as curveDefinitions} from './curve-definitions.mjs';
import {run as marketDates} from './market-dates.mjs';
import {run as workspaceAsOf} from './workspace-as-of.mjs';
import {run as regionalCloses} from './regional-closes.mjs';
import {run as aiSettings} from './ai-settings.mjs';
import {run as agentSettings} from './agent-settings.mjs';
import {run as usageSettings} from './usage-settings.mjs';
import {run as assistantWorkspace} from './assistant-workspace.mjs';
import {run as assistantPanel} from './assistant-panel.mjs';
import {run as pilotClose} from './pilot-close.mjs';
import {run as notices} from './notices.mjs';
import {run as intervalSeries} from './interval-series.mjs';
import {run as intervalCurves} from './interval-curves.mjs';
import {run as valuationStatus} from './valuation-status.mjs';
import {run as exchangeIntake} from './exchange-intake.mjs';
async function marketNavigation(browser){await startupRequests(browser);await dateContext(browser);await marketNavigationRead(browser);await curveRendering(browser);await marketsDesk(browser);await deliveryDesk(browser);await startupAccess(browser);await reference(browser);await marketContext(browser);await scheduleExamples(browser);await referenceEditor(browser);await navigationCache(browser);await lazyReads(browser);}
async function tradingNavigation(browser){await blotterStreaming(browser);await futuresLoading(browser);await futuresAdmission(browser);await futures(browser);await newTradePage(browser);}
// The Dashboard shares the risk suite's browser: each owned browser opens a preview session, and the preview caps them.
async function ppaEntry(browser){await ppa(browser);await ppaComposed(browser);}
async function riskAndDashboard(browser){await risk(browser);await riskWorkspace(browser);await dashboard(browser);}
// The table interactions and the Blotter workbench's scenarios share one browser, and so one preview session, for the same reason.
async function tablesAndBlotter(browser){await tableInteractions(browser);await blotterPlace(browser);await blotterDetails(browser);await blotterScope(browser);await blotterShell(browser);}
// The standard fixture initially has futures only. Book both product families
// through their editor checks before exercising mixed-portfolio risk and the Dashboard's Positions.
async function administrationAndPolicies(browser){await operatingSettings(browser);await administration(browser);}
const standardSuites=[['market navigation',marketNavigation],['profile dialog',profileDialog],['administration and operating settings',administrationAndPolicies],['power TOUs',power],['party editors',parties],['futures',tradingNavigation],['trade editor',tradeEditor],['financial swaps',swaps],['risk and dashboard',riskAndDashboard],['table interactions and the Blotter workbench',tablesAndBlotter],['units and precision',units],['saved-change notices',notices]];
if(process.argv.length!==4&&!(process.argv.length===5&&['--curve-marks','--gas-curve-mark','--ephemeral-contexts','--structured-trading','--structured-power','--async-workbench','--lifecycle-swaps','--power-publication','--as-of-profile','--desktop-blotter','--curve-objects','--contract-observation-curve','--contract-pricing-controls','--publication-controls','--price-authoring-recovery','--price-authoring','--context','--gas-operations','--gas-billing','--gas-indexed','--gas-charges','--gas-imbalance','--gas-exercise','--gas-swing','--gas-pricing','--gas-amendments','--gas-delivery-quantity','--gas-in-term','--blotter-updates','--blotter-state','--physical-assistant','--assistant-workspace','--gas-basis-demo','--facility-quantities','--monte-carlo-risk','--risk-report','--historical-risk','--parametric-risk','--factor-history','--blotter-loading','--unified-trading','--physical-lng','--physical-crude','--indexed-crude','--crude-setup','--gas-references','--physical-gas','--deal-ticket','--markets-desk','--demo-instruments','--factor-swaps','--scheduled-swaps','--side-observations','--swaps','--ppa','--ppa-release','--ppa-follow','--assistant','--pilot-close','--contract-dates','--units','--parties-power','--exchange','--exchange-intake','--futures-options','--risk','--risk-workspace','--jobs','--live-calculation','--custom-curves','--market-dates','--reference-editor','--interval-series','--interval-curves','--valuation-status','--close-out'].includes(process.argv[4])))throw Error('Invoke through tools/run_preview.py --browser-check --browser /path/to/browser');
const authoringSuites=new Map([['--curve-marks',curveMarks],['--gas-curve-mark',gasMark],['--structured-trading',structuredTrading],['--structured-power',structuredPower],['--async-workbench',asyncWorkbench],['--lifecycle-swaps',async browser=>{await swapSettlement(browser);await swapNetting(browser);}],['--power-publication',powerPublication],['--as-of-profile',async browser=>{await regionalCloses(browser);await profileDialog(browser);}],['--desktop-blotter',async browser=>{await navigationCache(browser);await blotterShell(browser);await blotterPlace(browser);await tableInteractions(browser);}],['--curve-objects',curveObjects],['--contract-observation-curve',contractObservationCurve],['--contract-pricing-controls',contractPricingControls],['--publication-controls',publicationControls],['--price-authoring-recovery',priceAuthoringRecovery],['--exchange-intake',exchangeIntake]]);
const focusedAuthoring=authoringSuites.get(process.argv[4]);
let total=0;
for(const [name,run] of (process.argv[4]==='--ephemeral-contexts'?[['runtime contexts',ephemeralContexts]]:focusedAuthoring?[[process.argv[4].slice(2),focusedAuthoring]]:process.argv[4]==='--price-authoring'?[['contract and publication editors',priceAuthoring],['contract pricing controls',contractPricingControls],['publication controls',publicationControls],['authoring recovery',priceAuthoringRecovery]]:process.argv[4]==='--context'?[['context failure recovery',contextRecovery]]:process.argv[4]==='--gas-operations'?[['manual gas delivery operations',gasOperations]]:process.argv[4]==='--gas-billing'?[['gas commercial billing',gasBilling]]:process.argv[4]==='--gas-imbalance'?[['gas imbalance cash-out',gasImbalance]]:process.argv[4]==='--gas-charges'?[['gas charges',gasCharges]]:process.argv[4]==='--gas-swing'?[['bounded gas swing',gasSwing]]:process.argv[4]==='--gas-exercise'?[['gas exercise rights',gasExercise]]:process.argv[4]==='--gas-pricing'?[['gas pricing entries',gasPricing]]:process.argv[4]==='--gas-indexed'?[['gas indexed payments',gasIndexed]]:process.argv[4]==='--gas-amendments'?[['gas amendments',gasAmendments]]:process.argv[4]==='--gas-delivery-quantity'?[['selected delivery quantities',gasDeliveryQuantity]]:process.argv[4]==='--gas-in-term'?[['in-term gas measures and states',gasInTerm]]:process.argv[4]==='--physical-assistant'?[['physical assistant context',physicalAssistant]]:process.argv[4]==='--gas-basis-demo'?[['gas basis and final allocation demo',gasBasisDemo]]:process.argv[4]==='--blotter-updates'?[['Blotter value updates',blotterUpdates]]:process.argv[4]==='--blotter-state'?[['position SideSchedules',positionSchedules],['Blotter retained state',navigationCache],['Blotter value updates',blotterUpdates]]:process.argv[4]==='--assistant-workspace'?[['assistant workspace',assistantWorkspace]]:process.argv[4]==='--facility-quantities'?[['facility quantity ledgers',facilityQuantities]]:process.argv[4]==='--risk-report'?[['large retained risk report',riskReport]]:process.argv[4]==='--monte-carlo-risk'?[['Monte Carlo risk',monteCarloRisk]]:process.argv[4]==='--historical-risk'?[['historical risk',historicalRisk]]:process.argv[4]==='--parametric-risk'?[['parametric risk',parametricRisk]]:process.argv[4]==='--factor-history'?[['aligned factor history',factorHistory]]:process.argv[4]==='--blotter-loading'?[['blotter loading',tradingNavigation]]:process.argv[4]==='--unified-trading'?[['unified trading',unifiedTrading]]:process.argv[4]==='--markets-desk'?[['markets desk',marketsDesk],['delivery desk',deliveryDesk],['lazy UI reads',lazyReads]]:process.argv[4]==='--crude-setup'?[['physical workspace',physicalWorkspace],['crude delivery setup',crudeSetup]]:process.argv[4]==='--physical-lng'?[['physical LNG',physicalLng],['LNG certified cash',lngCertifiedCash]]:process.argv[4]==='--indexed-crude'?[['indexed crude',indexedCrude]]:process.argv[4]==='--physical-crude'?[['physical crude',physicalCrude]]:process.argv[4]==='--gas-references'?[['gas references without price frames',gasReferences]]:process.argv[4]==='--physical-gas'?[['physical gas',physicalGas]]:process.argv[4]==='--deal-ticket'?[['deal ticket',dealTicket]]:process.argv[4]==='--demo-instruments'?[['Blotter streaming',blotterStreaming],['mixed demo instruments',demoInstruments],['separate trade windows',positionPopout],['Blotter close-out refusals',blotterCloseOutRefusals]]:process.argv[4]==='--close-out'?[['Blotter close-out',blotterCloseOut],['Blotter position adjustments',blotterAdjustments]]:process.argv[4]==='--factor-swaps'?[['typed factor swaps',factorSwaps]]:process.argv[4]==='--scheduled-swaps'?[['qualified scheduled authoring',scheduledAuthoring],['scheduled financial swaps',scheduledSwaps],['financial swap settlement',swapSettlement],['intra-trade net settlement',swapNetting]]:process.argv[4]==='--side-observations'?[['side observation schedules',swapObservations],['financial swaps',swaps]]:process.argv[4]==='--swaps'?[['financial swaps',swaps]]:process.argv[4]==='--ppa'?[['PPA booking and inspection',ppaEntry]]:process.argv[4]==='--ppa-release'?[['PPA booking release',ppaRelease]]:process.argv[4]==='--ppa-follow'?[['PPA booking follow',ppaFollow]]:process.argv[4]==='--live-calculation'?[['live calculation',liveCalculation]]:process.argv[4]==='--assistant'?[['page-assistant settings',aiSettings],['agents',agentSettings],['usage',usageSettings],['assistant panel',assistantPanel],['pop-out Blotter',blotterPopout]]:process.argv[4]==='--interval-series'?[['temporal browsing',temporalBrowsing],['interval series',intervalSeries],['market context',marketContext]]:process.argv[4]==='--interval-curves'?[['interval curves',intervalCurves]]:process.argv[4]==='--valuation-status'?[['valuation status',valuationStatus]]:process.argv[4]==='--pilot-close'?[['generated pilot closes',pilotClose]]:process.argv[4]==='--contract-dates'?[['shared contract dates',contractDates],['curve definitions',curveDefinitions]]:process.argv[4]==='--reference-editor'?[['reference editor',referenceEditor]]:process.argv[4]==='--market-dates'?[['workspace As of and Back',workspaceAsOf],['market close calendar',marketDates],['regional close sessions',regionalCloses]]:process.argv[4]==='--custom-curves'?[['curve composition',curveComposition],['curve objects',curveObjects],['custom curves',customCurves],['curve activation',curveActivation]]:process.argv[4]==='--jobs'?[['jobs',jobs]]:process.argv[4]==='--risk-workspace'?[['Risk results workspace',riskWorkspace]]:process.argv[4]==='--risk'?[['risk',risk],['Risk results workspace',riskWorkspace],['risk at the closes of one date',riskCloses]]:process.argv[4]==='--exchange'?[['exchange futures',exchange]]:process.argv[4]==='--futures-options'?[['futures options',futuresOptions],['options',optionChains],['vol surfaces',volSurfaces]]:process.argv[4]==='--units'?[['units and precision',units]]:process.argv[4]==='--parties-power'?[['power TOUs',power],['party editors',parties]]:standardSuites)){

  const passed=await withOwnedBrowser(process.argv[2],process.argv[3],run);total+=passed;console.log(`${passed} ${name} browser checks passed.`);
}
if(process.argv.length===4)total+=await checkProfileLifetime(process.argv[2],process.argv[3]);
console.log(`${total} owned browser checks passed.`);
