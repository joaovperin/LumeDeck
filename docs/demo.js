const byId = id => document.getElementById(id);
for (let i = 0; i < 42; i++) {
  const wave = document.createElementNS("http://www.w3.org/2000/svg", "path");
  wave.setAttribute("d", `M0 ${640 + i*7} C520 ${775 - i*7}, 770 ${390 + i*12}, 1130 ${588 + i*2} S1520 ${10 + i*8}, 1770 ${90 + i*10}`);
  wave.setAttribute("opacity", 0.13 + i/165);
  byId("lines").append(wave);
}
let released = false;
const chart = byId("chart").getAttribute("d");
function display(page) {
  for (const name of ["apps","specs","memory"]) byId(name).hidden = page !== name;
  byId("library").setAttribute("aria-pressed",page === "apps");
  byId("hardware").setAttribute("aria-pressed",page === "specs");
}
byId("library").onclick = () => display("apps");
byId("hardware").onclick = () => display("specs");
byId("free").onclick = () => display("memory");
byId("cancel").onclick = () => display("apps");
byId("simulate").onclick = () => {
  released = !released;
  byId("used").textContent = released ? "26%" : "76%";
  byId("used").parentNode.style.setProperty("--level",byId("used").textContent);
  byId("chart").setAttribute("d",released ? "M0 9 12 7 19 10 23 8 32 27 45 23 53 26 72 24 94 25" : chart);
  byId("status").textContent = released ? "Simulação · 8 GB de VRAM liberados" : "Demonstração interativa · dados simulados";
  byId("model").lastElementChild.textContent = released ? "Modelo descarregado" : "Modelo de exemplo · 8 GB";
  byId("simulate").textContent = released ? "Reiniciar demonstração" : "Simular descarregamento";
};
