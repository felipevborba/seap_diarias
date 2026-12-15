import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, AutoComplete, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { Indicador } from '@seap/components/ui/Graficos';
import { fmtData, fmtNumero, hojeIso } from '@seap/lib/formato';
import { useDados, useUnidades } from '@seap/lib/useDados';
import { SeloEscala, TIPOS_REFORCO, TURNOS, buscarPolicial, inicioMesIso, rotuloTipoReforco, rotuloTurno } from '../lib/custodia';
import { SeletorMes, mesDe, mesIso } from './Cotas';
import { SeletorPeriodo, periodoInicial } from '../lib/periodo';

/**
 * Reforços nas unidades. Central: todas as unidades. Supervisor (portal): só a sua unidade, com o saldo da cota.
 * Cancelar pede motivo e mantém o registro.
 */
export default function Reforcos({ portal = false }) {
  const perfil = usePerfil();
  const pode = portal || perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const unidades = useUnidades();
  const [mes, setMes] = useState(mesDe(inicioMesIso()));
  const [unidadeId, setUnidadeId] = useState('');
  const { dados, carregando, erro, recarregar } = useDados(portal ? '/api/portal/reforcos' : '/api/reforcos', portal ? { mes: mesIso(mes) } : { mes: mesIso(mes), unidadeId });
  const lista = portal ? dados?.reforcos : dados;
  const [form, setForm] = useState(null);
  const [cancelando, setCancelando] = useState(null);
  const [motivo, setMotivo] = useState('');
  const [erroForm, setErroForm] = useState('');
  const [relatorio, setRelatorio] = useState(null);
  const [baixando, setBaixando] = useState(false);
  const base = portal ? '/api/portal/reforcos' : '/api/reforcos';
  const paramsRelatorio = () => ({ de: relatorio.de, ate: relatorio.ate, ...(!portal && unidadeId ? { unidadeId } : {}) });
  const baixarExcel = async () => {
    setBaixando(true);
    const r = await api.download(`${base}/exportar`, paramsRelatorio(), `pjes_reforcos_${relatorio.de}_a_${relatorio.ate}.xlsx`);
    setBaixando(false);
    if (!r.success) avisar(r.message, 'erro');
  };
  const imprimir = () => window.open(`${portal ? '/portal/reforcos' : '/reforcos'}/imprimir?${new URLSearchParams(paramsRelatorio())}`, '_blank', 'noopener');

  const novo = () => { setErroForm(''); setForm({ data: hojeIso(), turno: 'DIA', unidadeId: portal ? String(dados?.unidade || '') : unidadeId, tipoReforco: 'OUTROS', motivo: '', policial: null }); };
  const salvar = async (e) => {
    e.preventDefault();
    if (!form.policial) { setErroForm('Escolha o policial.'); return; }
    const corpo = { data: form.data, turno: form.turno, unidadeId: Number(form.unidadeId), tipoReforco: form.tipoReforco, motivo: form.motivo, servidorId: form.policial.id };
    const r = await api.post(portal ? '/api/portal/reforcos' : '/api/reforcos', corpo);
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };
  const cancelar = async (e) => {
    e.preventDefault();
    const r = await api.post(`${portal ? '/api/portal/reforcos' : '/api/reforcos'}/${cancelando.id}/cancelamento`, { motivo });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setCancelando(null);
    recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo={portal ? 'Reforços da unidade' : 'Reforços'}
        subtitulo={portal ? 'Lance os policiais de reforço da sua unidade. Cada reforço usa uma cota do mês.' : 'Reforços lançados pelos supervisores e pela Central, por unidade e mês.'}
        acoes={<>
          <button type="button" className="btn-secundario" onClick={() => setRelatorio(periodoInicial())}><Icone nome="summarize" /> Relatório</button>
          {pode && <button type="button" className="btn-primario" onClick={novo}><Icone nome="add" /> Lançar reforço</button>}
        </>} />
      <div className="cartao p-4 mb-4 flex flex-wrap items-end gap-4">
        <SeletorMes mes={mes} onChange={setMes} />
        {!portal && (
          <label className="flex flex-col gap-1.5"><span className="rotulo">Unidade</span>
            <select className="campo !w-72" value={unidadeId} onChange={(e) => setUnidadeId(e.target.value)}>
              <option value="">Todas</option>{unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
            </select></label>
        )}
      </div>
      {portal && dados && (
        <div className="grid grid-cols-3 gap-gutter-grid mb-gutter-grid">
          <Indicador destaque rotulo="Saldo da cota" valor={fmtNumero(dados.saldo)} />
          <Indicador rotulo="Cota do mês" valor={fmtNumero(dados.cota)} />
          <Indicador rotulo="Usadas" valor={fmtNumero(dados.usadas)} />
        </div>
      )}
      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !lista?.length ? <Vazio icone="group_add" texto="Nenhum reforço neste mês." /> : (
          <div className="overflow-x-auto">
            <table className="tabela">
              <thead><tr><th>Data</th><th>Turno</th>{!portal && <th>Unidade</th>}<th>Policial</th><th>Tipo</th><th>Motivo</th><th>Situação</th>{pode && <th />}</tr></thead>
              <tbody>
                {lista.map((r) => (
                  <tr key={r.id} className={r.situacao === 'ESCALADO' ? '' : 'opacity-60'}>
                    <td className="tabular whitespace-nowrap">{fmtData(r.data)}</td>
                    <td>{rotuloTurno(r.turno)}</td>
                    {!portal && <td>{r.unidade}</td>}
                    <td><span className="font-semibold">{r.policial}</span>{r.matricula && <div className="font-label-md text-label-md text-on-surface-variant">Mat. {r.matricula}</div>}</td>
                    <td className="whitespace-nowrap">{rotuloTipoReforco(r.tipoReforco)}</td>
                    <td className="max-w-md break-words">{r.motivo}<div className="font-label-md text-label-md text-on-surface-variant">{r.criadoPor}</div></td>
                    <td><SeloEscala item={r} /></td>
                    {pode && <td className="text-right">{r.situacao === 'ESCALADO' && <button type="button" className="btn-icone hover:!text-error" aria-label={`Cancelar reforço de ${r.policial}`} title="Cancelar" onClick={() => { setErroForm(''); setMotivo(''); setCancelando(r); }}><Icone nome="cancel" /></button>}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <Modal aberto={!!form} titulo="Lançar reforço" onFechar={() => setForm(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button><button type="submit" form="form-reforco" className="btn-primario"><Icone nome="save" /> Lançar</button></>}>
        {form && (
          <form id="form-reforco" onSubmit={salvar} className="grid grid-cols-1 sm:grid-cols-2 gap-form-element-gap">
            <Alerta className="sm:col-span-2">{erroForm}</Alerta>
            <Campo rotulo="Data *"><CampoData required value={form.data} min={portal ? hojeIso() : undefined} onChange={(e) => setForm({ ...form, data: e.target.value })} /></Campo>
            <Campo rotulo="Turno *">
              <select className="campo" value={form.turno} onChange={(e) => setForm({ ...form, turno: e.target.value })}>{TURNOS.map((t) => <option key={t.valor} value={t.valor}>{t.rotulo}</option>)}</select>
            </Campo>
            {!portal && (
              <Campo rotulo="Unidade *" className="sm:col-span-2">
                <select className="campo" required value={form.unidadeId} onChange={(e) => setForm({ ...form, unidadeId: e.target.value })}>
                  <option value="">Escolha</option>{unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
                </select>
              </Campo>
            )}
            <Campo rotulo="Tipo *" className="sm:col-span-2">
              <select className="campo" value={form.tipoReforco} onChange={(e) => setForm({ ...form, tipoReforco: e.target.value })}>{TIPOS_REFORCO.map((t) => <option key={t.valor} value={t.valor}>{t.rotulo}</option>)}</select>
            </Campo>
            <Campo rotulo="Policial *" className="sm:col-span-2">
              <AutoComplete id="policial-reforco" valor={form.policial} onSelecionar={(p) => setForm({ ...form, policial: p })} buscar={buscarPolicial(portal ? '/api/portal/policiais' : '/api/policiais/buscar')}
                placeholder="Nome ou matrícula" rotuloSelecionado={(p) => `${p.nome}${p.matricula ? ` · Mat. ${p.matricula}` : ''}${p.unidade ? ` · ${p.unidade}` : ''}`}
                renderItem={(p) => <div><div className="font-semibold">{p.nome}</div><div className="font-label-md text-label-md text-on-surface-variant">{p.matricula ? `Mat. ${p.matricula}` : ''}{p.unidade ? ` · ${p.unidade}` : ''}{p.bloqueado ? ' · bloqueado' : ''}</div></div>} />
            </Campo>
            <Campo rotulo="Motivo *" className="sm:col-span-2"><input className="campo" required maxLength={500} value={form.motivo} onChange={(e) => setForm({ ...form, motivo: e.target.value })} placeholder="Ex.: transferência de presos, revista, visita da OAB" /></Campo>
            {form.policial?.bloqueado && <Alerta tipo="aviso" className="sm:col-span-2">Este policial está bloqueado hoje e não pode ser escalado no período do bloqueio.</Alerta>}
          </form>
        )}
      </Modal>
      <Modal aberto={!!relatorio} titulo="Relatório de reforços" onFechar={() => setRelatorio(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setRelatorio(null)}>Fechar</button>
          <button type="button" className="btn-secundario" onClick={imprimir}><Icone nome="print" /> Imprimir ou PDF</button>
          <button type="button" className="btn-primario" disabled={baixando} onClick={baixarExcel}><Icone nome="download" /> {baixando ? 'Gerando...' : 'Baixar Excel'}</button></>}>
        {relatorio && (
          <div className="flex flex-col gap-form-element-gap">
            <SeletorPeriodo valor={relatorio} onChange={setRelatorio} />
            <Selo>{portal ? 'Reforços da sua unidade' : unidadeId ? `Unidade: ${unidades.find((u) => String(u.id) === String(unidadeId))?.nome || ''}` : 'Todas as unidades'}, lançados e cancelados, com data, nome, matrícula e motivo. O arquivo registra a data e a hora em que foi gerado.</Selo>
          </div>
        )}
      </Modal>
      <Modal aberto={!!cancelando} titulo="Cancelar reforço" onFechar={() => setCancelando(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setCancelando(null)}>Voltar</button><button type="submit" form="form-cancelar" className="btn-perigo">Cancelar reforço</button></>}>
        {cancelando && (
          <form id="form-cancelar" onSubmit={cancelar} className="flex flex-col gap-form-element-gap">
            <p className="font-body-md text-body-md">{cancelando.policial} · {fmtData(cancelando.data)} ({rotuloTurno(cancelando.turno).toLowerCase()})</p>
            <Alerta>{erroForm}</Alerta>
            <Selo>O registro continua no histórico e a cota volta ao saldo.</Selo>
            <Campo rotulo="Motivo *"><input className="campo" required autoFocus maxLength={500} value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="Ex.: lançado no policial errado" /></Campo>
          </form>
        )}
      </Modal>
    </>
  );
}
