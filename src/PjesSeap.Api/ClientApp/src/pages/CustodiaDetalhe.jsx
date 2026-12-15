import React, { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, fmtDataHora, hojeIso } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { SeloEscala, SeloSituacao } from '../lib/custodia';
import { AcaoCustodia } from './Custodias';

const EVENTOS = {
  INTERNACAO: ['login', 'Internação'], SETOR: ['edit_location_alt', 'Setor'], TRANSFERENCIA: ['swap_horiz', 'Transferência'],
  SAIDA: ['logout', 'Saída'], REABERTURA: ['undo', 'Reabertura'], CORRECAO: ['edit_note', 'Correção'],
};

function Info({ rotulo, children }) {
  return (
    <div>
      <p className="font-label-md text-label-md uppercase tracking-wider text-on-surface-variant">{rotulo}</p>
      <p className="font-body-md text-body-md">{children || '—'}</p>
    </div>
  );
}

export default function CustodiaDetalhe() {
  const { id } = useParams();
  const navigate = useNavigate();
  const avisar = useAviso();
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const { dados, carregando, erro, recarregar } = useDados(`/api/custodias/${id}`);
  const escalados = useDados(`/api/escala/custodia/${id}`).dados || [];
  const [acao, setAcao] = useState(null);
  const [form, setForm] = useState(null); // correção ou reabertura
  const [erroForm, setErroForm] = useState('');

  if (carregando && !dados) return <Carregando />;
  if (!dados) return <Alerta>{erro}</Alerta>;
  const c = dados.custodia;
  const internado = c.situacao === 'INTERNADO';

  const salvarForm = async (e) => {
    e.preventDefault();
    const r = form.tipo === 'reabrir'
      ? await api.post(`/api/custodias/${id}/reabertura`, { motivo: form.motivo })
      : await api.put(`/api/custodias/${id}/correcao`, { dataEntrada: form.dataEntrada, dataSaida: internado ? null : form.dataSaida, interior: form.interior, motivo: form.motivo, pelaUnidade: form.pelaUnidade });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };

  const excluir = async () => {
    if (!window.confirm('Excluir esta custódia? Use só para cadastro feito por engano.')) return;
    const r = await api.del(`/api/custodias/${id}`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) navigate('/custodias');
  };

  return (
    <>
      <CabecalhoPagina titulo={c.detento} subtitulo={`Prontuário ${c.prontuario}${c.unidade ? ` · ${c.unidade}` : ''}`}
        acoes={<Link to="/custodias" className="btn-secundario"><Icone nome="arrow_back" /> Voltar</Link>} />

      <div className="grid grid-cols-1 xl:grid-cols-3 gap-gutter-grid">
        <div className="xl:col-span-2 flex flex-col gap-gutter-grid">
          <section className="cartao p-padding-card">
            <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
              <div className="flex items-center gap-2"><SeloSituacao situacao={c.situacao} />{c.interior ? <Selo>Interior</Selo> : <Selo>Capital</Selo>}{c.pelaUnidade ? <Selo cor="amarelo">Acompanhada pela unidade (sem escala da Central)</Selo> : <Selo>Acompanhada pela Central</Selo>}</div>
              {opera && (
                <div className="flex flex-wrap gap-2">
                  {internado && (
                    <>
                      <button type="button" className="btn-secundario" onClick={() => setAcao('setor')}><Icone nome="edit_location_alt" /> Setor</button>
                      <button type="button" className="btn-secundario" onClick={() => setAcao('transferir')}><Icone nome="swap_horiz" /> Transferir</button>
                      <button type="button" className="btn-primario" onClick={() => setAcao('saida')}><Icone nome="logout" /> Registrar saída</button>
                    </>
                  )}
                  {!internado && <button type="button" className="btn-secundario" onClick={() => { setErroForm(''); setForm({ tipo: 'reabrir', motivo: '' }); }}><Icone nome="undo" /> Reabrir</button>}
                  <button type="button" className="btn-secundario" onClick={() => { setErroForm(''); setForm({ tipo: 'corrigir', dataEntrada: c.dataEntrada, dataSaida: c.dataSaida || '', interior: c.interior, pelaUnidade: c.pelaUnidade, motivo: '' }); }}>
                    <Icone nome="edit_note" /> Corrigir
                  </button>
                </div>
              )}
            </div>
            <div className="grid grid-cols-2 md:grid-cols-4 gap-4">
              <Info rotulo="Hospital">{c.localSigla ? `${c.localSigla} - ${c.local}` : c.local}</Info>
              <Info rotulo="Região">{c.regiao}</Info>
              <Info rotulo="Setor">{c.setor}</Info>
              <Info rotulo="Entrada">{fmtData(c.dataEntrada)}</Info>
              <Info rotulo={internado ? 'Dias internado' : 'Saída'}>{internado ? c.dias : `${fmtData(c.dataSaida)} (${c.dias} dias)`}</Info>
              <div className="col-span-2 md:col-span-3"><Info rotulo="Observação">{dados.observacao}</Info></div>
            </div>
          </section>

          <section className="cartao p-padding-card">
            <h3 className="font-headline-sm text-headline-sm text-primary mb-4">Linha do tempo</h3>
            <ol className="relative border-l-2 border-outline-variant ml-3 flex flex-col gap-5">
              {dados.eventos.map((e) => {
                const [icone, rotulo] = EVENTOS[e.tipo] || ['circle', e.tipo];
                return (
                  <li key={e.id} className="ml-6">
                    <span className="absolute -left-[15px] flex items-center justify-center w-7 h-7 rounded-full bg-primary-fixed text-on-primary-fixed-variant"><Icone nome={icone} className="text-base" /></span>
                    <p className="font-body-md text-body-md"><strong>{rotulo}</strong> em {fmtData(e.data)} · {e.descricao}</p>
                    <p className="font-label-md text-label-md text-on-surface-variant">Registrado por {e.usuarioNome || 'sistema'} em {fmtDataHora(e.registradoEm)}</p>
                  </li>
                );
              })}
            </ol>
          </section>
        </div>

        <aside className="flex flex-col gap-gutter-grid">
          <section className="cartao p-padding-card">
            <h3 className="font-body-lg text-body-lg font-semibold mb-3">Policiais escalados ({escalados.filter((x) => x.situacao === 'ESCALADO' && x.servidorId).length})</h3>
            {!escalados.length ? <p className="font-body-md text-body-md text-on-surface-variant">Ninguém escalado ainda.</p> : (
              <ul className="flex flex-col gap-2 max-h-[420px] overflow-y-auto">
                {escalados.map((x) => (
                  <li key={x.id} className={x.situacao === 'ESCALADO' ? '' : 'opacity-60'}>
                    <p className="font-body-md text-body-md"><span className="tabular">{fmtData(x.data)}</span> · {x.turno === 'DIA' ? 'dia' : 'noite'} · <strong>{x.policial || 'Vaga emergencial'}</strong></p>
                    <div className="flex flex-wrap gap-1">{(x.situacao !== 'ESCALADO' || !x.servidorId) && <SeloEscala item={x} />}{x.emergencial && x.servidorId && <Selo cor="vermelho">Emergencial</Selo>}</div>
                    {x.situacao !== 'ESCALADO' && x.motivo && <p className="font-label-md text-label-md text-on-surface-variant">{x.motivo}</p>}
                  </li>
                ))}
              </ul>
            )}
          </section>
          <section className="cartao p-padding-card">
            <h3 className="font-body-lg text-body-lg font-semibold mb-3">Outras internações do detento</h3>
            {!dados.outrasInternacoes.length ? <p className="font-body-md text-body-md text-on-surface-variant">Nenhuma.</p> : (
              <ul className="flex flex-col gap-2">
                {dados.outrasInternacoes.map((o) => (
                  <li key={o.id} className="flex items-center justify-between gap-2">
                    <Link className="hover:underline" to={`/custodias/${o.id}`}>{o.localSigla || o.local} · {fmtData(o.dataEntrada)}{o.dataSaida ? ` a ${fmtData(o.dataSaida)}` : ''}</Link>
                    <SeloSituacao situacao={o.situacao} />
                  </li>
                ))}
              </ul>
            )}
          </section>
          {perfil === 'ADMIN' && dados.eventos.length === 1 && (
            <button type="button" className="btn-secundario hover:!text-error" onClick={excluir}><Icone nome="delete" /> Excluir (cadastro por engano)</button>
          )}
        </aside>
      </div>

      <AcaoCustodia acao={acao} custodia={acao ? c : null} onFechar={() => setAcao(null)} onSalvo={recarregar} />

      <Modal aberto={!!form} titulo={form?.tipo === 'reabrir' ? 'Reabrir custódia' : 'Corrigir custódia'} onFechar={() => setForm(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button>
          <button type="submit" form="form-custodia" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-custodia" onSubmit={salvarForm} className="flex flex-col gap-form-element-gap">
            <Alerta>{erroForm}</Alerta>
            {form.tipo === 'reabrir' ? (
              <Alerta tipo="info">A saída registrada fica na linha do tempo e o detento volta a constar como internado.</Alerta>
            ) : (
              <div className="grid grid-cols-2 gap-form-element-gap">
                <Campo rotulo="Entrada *"><CampoData required max={hojeIso()} value={form.dataEntrada} onChange={(e) => setForm({ ...form, dataEntrada: e.target.value })} /></Campo>
                {!internado && <Campo rotulo="Saída *"><CampoData required min={form.dataEntrada} max={hojeIso()} value={form.dataSaida} onChange={(e) => setForm({ ...form, dataSaida: e.target.value })} /></Campo>}
                <label className="col-span-2 inline-flex items-center gap-2"><input type="checkbox" checked={form.interior} onChange={(e) => setForm({ ...form, interior: e.target.checked })} /> Hospital do interior</label>
                <label className="col-span-2 inline-flex items-center gap-2"><input type="checkbox" checked={form.pelaUnidade} onChange={(e) => setForm({ ...form, pelaUnidade: e.target.checked })} /> Acompanhada pela própria unidade prisional (sem escala da Central)</label>
              </div>
            )}
            <Campo rotulo="Motivo *"><input className="campo" required maxLength={500} value={form.motivo} onChange={(e) => setForm({ ...form, motivo: e.target.value })} /></Campo>
          </form>
        )}
      </Modal>
    </>
  );
}
