import React, { useState } from 'react';
import api from '@seap/api';
import { Alerta, CabecalhoPagina, Carregando, Icone, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData } from '@seap/lib/formato';
import { useModalidades } from '../lib/modalidades';
import { SeloEscala, descreverEvento, fimMesIso, inicioMesIso, isoMais, rotuloPlantao, rotuloTurno } from '../lib/custodia';
import { SeletorMes, mesDe, mesIso } from './Cotas';
import RelatorioGerencial from './RelatorioGerencial';

const RELATORIOS = [
  ['completo', 'Completo (pagamento)', 'Um policial por linha, com os dias de cada tipo e o total. Abas de serviço ordinário e de escalas.', 'payments'],
  ['financeiro', 'Financeiro', 'PJES por policial com os dados bancários, valor unitário e total, sem o serviço ordinário.', 'account_balance'],
  ['cotas', 'Total de cotas', 'Por unidade: cota e uso de reforços e os PJES dos policiais lotados.', 'request_quote'],
  ['sad', 'Frequências para a SAD', 'Arquivo no modelo da SAD (FREQUENCIAS, matrícula, vínculo, data, PJES, rubrica). Pendências de matrícula em aba separada.', 'upload_file'],
];

export default function RelatoriosPjes() {
  const modalidades = useModalidades();
  const avisar = useAviso();
  const [mes, setMes] = useState(mesDe(inicioMesIso()));
  const [baixando, setBaixando] = useState('');
  const [filtro, setFiltro] = useState({ prontuario: '', policial: '', de: inicioMesIso(), ate: fimMesIso(), tipo: '', incluirNaoRealizadas: false });
  const [resultado, setResultado] = useState(null);
  const [erro, setErro] = useState('');
  const [consultando, setConsultando] = useState(false);
  const [dataEscala, setDataEscala] = useState(isoMais(1));
  const set = (k) => (e) => setFiltro({ ...filtro, [k]: e.target.type === 'checkbox' ? e.target.checked : e.target.value });

  const baixar = async (tipo) => {
    setBaixando(tipo);
    const r = await api.download(`/api/relatorios/${tipo}`, { mes: mesIso(mes) }, tipo === 'sad' ? `pjes_frequencias_sad_${mes}.xlsx` : `pjes_${tipo}_${mes}.xlsx`);
    setBaixando('');
    if (!r.success) avisar(r.message, 'erro');
  };
  const consultar = async (e) => {
    e.preventDefault();
    setErro('');
    setConsultando(true);
    const r = await api.get('/api/relatorios/consulta', filtro);
    setConsultando(false);
    if (!r.success) { setErro(r.message); setResultado(null); return; }
    setResultado(r.data);
  };

  return (
    <>
      <CabecalhoPagina titulo="Relatórios" subtitulo="Relatórios mensais para o pagamento e a GGP, escala diária para imprimir e consulta por prontuário ou policial." />
      <section className="cartao p-padding-card mb-gutter-grid">
        <div className="flex flex-wrap items-end justify-between gap-3 mb-4">
          <h3 className="font-headline-sm text-headline-sm text-primary">Mensais (Excel)</h3>
          <SeletorMes mes={mes} onChange={setMes} />
        </div>
        <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-4 gap-gutter-grid">
          {RELATORIOS.map(([tipo, titulo, texto, icone]) => (
            <div key={tipo} className="rounded-lg border border-outline-variant p-4 flex flex-col gap-2">
              <p className="font-body-lg text-body-lg font-semibold inline-flex items-center gap-2"><Icone nome={icone} className="text-primary" /> {titulo}</p>
              <p className="font-body-md text-body-md text-on-surface-variant flex-1">{texto}</p>
              <button type="button" className="btn-secundario self-start" disabled={!!baixando} onClick={() => baixar(tipo)}>
                <Icone nome="download" /> {baixando === tipo ? 'Gerando...' : 'Baixar'}
              </button>
            </div>
          ))}
        </div>
        <Alerta tipo="info" className="mt-4">Contam só as escalas realizadas. Férias, licenças e afastamentos ainda precisam ser conferidos com a planilha da GGP.</Alerta>
      </section>

      <RelatorioGerencial />

      <section className="cartao p-padding-card mb-gutter-grid flex flex-wrap items-end gap-3">
        <div className="mr-auto"><h3 className="font-headline-sm text-headline-sm text-primary">Escala diária</h3><p className="font-body-md text-body-md text-on-surface-variant">Para imprimir ou salvar em PDF.</p></div>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Data</span><CampoData value={dataEscala} onChange={(e) => e.target.value && setDataEscala(e.target.value)} /></label>
        <a className="btn-primario" href={`/escala/imprimir?data=${dataEscala}`} target="_blank" rel="noreferrer"><Icone nome="print" /> Abrir escala</a>
      </section>

      <section className="cartao p-padding-card">
        <h3 className="font-headline-sm text-headline-sm text-primary mb-4">Consulta</h3>
        <form onSubmit={consultar} className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-6 gap-3 items-end mb-4">
          <label className="flex flex-col gap-1.5"><span className="rotulo">Prontuário</span><input className="campo tabular" value={filtro.prontuario} onChange={set('prontuario')} /></label>
          <label className="flex flex-col gap-1.5 lg:col-span-2"><span className="rotulo">Policial</span><input className="campo" value={filtro.policial} onChange={set('policial')} placeholder="Nome ou matrícula" /></label>
          <label className="flex flex-col gap-1.5"><span className="rotulo">De</span><CampoData value={filtro.de} onChange={set('de')} /></label>
          <label className="flex flex-col gap-1.5"><span className="rotulo">Até</span><CampoData value={filtro.ate} min={filtro.de} onChange={set('ate')} /></label>
          <label className="flex flex-col gap-1.5"><span className="rotulo">Tipo</span>
            <select className="campo" value={filtro.tipo} onChange={set('tipo')}><option value="">Todos</option>{modalidades.map((m) => <option key={m.codigo} value={m.codigo}>{m.nome}{m.ativa ? '' : ' (desativada)'}</option>)}</select></label>
          <label className="inline-flex items-center gap-2 lg:col-span-4"><input type="checkbox" checked={filtro.incluirNaoRealizadas} onChange={set('incluirNaoRealizadas')} /> Incluir substituídos, faltas e retirados</label>
          <button type="submit" className="btn-primario lg:col-span-2" disabled={consultando}><Icone nome="search" /> Consultar</button>
        </form>
        <Alerta className="mb-3">{erro}</Alerta>
        {consultando ? <Carregando /> : resultado && (!resultado.length ? <Vazio icone="search_off" texto="Nada encontrado no período." /> : (
          <div className="overflow-x-auto">
            <p className="font-body-md text-body-md mb-2">{resultado.length} registro{resultado.length === 1 ? '' : 's'}</p>
            <table className="tabela">
              <thead><tr><th>Data</th><th>Turno</th><th>Evento</th><th>Policial</th><th>Lotação / plantão</th><th>Situação</th></tr></thead>
              <tbody>
                {resultado.map((e) => (
                  <tr key={e.id}>
                    <td className="tabular whitespace-nowrap">{fmtData(e.data)}</td>
                    <td>{rotuloTurno(e.turno)}</td>
                    <td>{descreverEvento(e)}{e.prontuario && <div className="font-label-md text-label-md text-on-surface-variant">Pront. {e.prontuario}</div>}</td>
                    <td><span className="font-semibold">{e.policial || 'Vaga'}</span>{e.matricula && <div className="font-label-md text-label-md text-on-surface-variant">Mat. {e.matricula}</div>}</td>
                    <td>{[e.lotacaoPolicial, e.plantao && rotuloPlantao(e.plantao)].filter(Boolean).join(' · ') || '—'}</td>
                    <td><SeloEscala item={e} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ))}
      </section>
    </>
  );
}
