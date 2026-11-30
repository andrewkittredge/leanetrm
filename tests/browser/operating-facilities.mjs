export async function openOperatingFacility(driver,id,version){
 const selector='#physical-power-page .operating-facility-directory .tabulator-row[data-row-key='+JSON.stringify(id+'/'+version)+']';
 await driver.wait('!!document.querySelector('+JSON.stringify(selector)+')');
 await driver.click(selector);await driver.wait(driver.idle);
}
export async function editOperatingFacility(driver){
 await driver.evaluate("(()=>{const form=document.querySelector('#physical-power-page form');const details=form.closest('details');if(details)details.open=true;})()");
}
