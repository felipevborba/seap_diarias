import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, AutoComplete, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, fmtDataHora } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { PLANTOES, SeloEscala, buscarPolicial, isoMais, rotuloPlantao } from '../lib/custodia';

const TURNOS = [['dia', 'DIA', 'Dia'], ['noite', 'NOITE', 'Noite']];

/** Lista de candidatos (quem lançou data) ordenada pelo ranking do mês; a Central marca e escala. */
function Candidatos({ alvo, data, porTurno, onFechar, onSalvo }) {
  const avisar = useAviso();
  const regioes = useDados('/api/cadastros/regioes').dados || [];
  const [filtro, setFiltro] = useState({ plantoes: [], regiaoIds: [], incluirBloqueados: false });
  const [lista, setLista] = useState(null);
  const [marcados, setMarcados] = useState([]);
  const [excedente, setExcedente] = useState({ autorizar: false, motivo: '' });
  const [erro, setErro] = useState('');

  useEffect(() => {
    if (!alvo) return;
    setLista(null);
    api.get('/api/escala/candidatos', {
      data, turno: alvo.turno, tipo: alvo.evento.tipo, custodiaId: alvo.evento.custodiaId, localId: alvo.evento.localId,
      plantoes: filtro.plantoes, regiaoIds: filtro.regiaoIds, incluirBloqueados: filtro.incluirBloqueados,
    }).then((r) => (r.success ? setLista(r.data) : setErro(r.message)));
  }, [alvo, data, filtro]);

  if (!alvo) return null;
  const custodia = alvo.evento.tipo === 'CUSTODIA';
  const ocupados = alvo.ocupados;
  const passa = custodia && ocupados + marcados.length > porTurno;
  const alternar = (lista, v) => (lista.includes(v) ? lista.filter((x) => x !== v) : [...lista, v]);
  const fechar = () => { setMarcados([]); setExcedente({ autorizar: false, motivo: '' }); setErro(''); onFechar(); };

  const escalar = async () => {
    setErro('');
    const r = await api.post('/api/escala', {
      data, turno: alvo.turno, tipo: alvo.evento.tipo, custodiaId: alvo.evento.custodiaId, localId: alvo.evento.localId,
      servidorIds: marcados, autorizarExcedente: excedente.autorizar, motivo: excedente.motivo,
    });
    if (!r.success) { setErro(r.message); return; }
    avisar(r.message);
    fechar();
    onSalvo();
  };

  return (
    <Modal aberto titulo={`Escalar · ${alvo.evento.localSigla || alvo.evento.local} · ${fmtData(data)} · ${alvo.turno === 'DIA' ? 'dia' : 'noite'}`} onFechar={fechar} largura="max-w-5xl"
      rodape={<>
        <span className="mr-auto font-body-md text-body-md text-on-surface-variant">
          {marcados.length} marcado{marcados.length === 1 ? '' : 's'}{custodia ? ` · ${ocupados + marcados.length} de ${porTurno} no turno` : ''}
        </span>
        <button type="button" className="btn-secundario" onClick={fechar}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={!marcados.length || (passa && (!excedente.autorizar || !excedente.motivo.trim()))} onClick={escalar}>
          <Icone nome="how_to_reg" /> Escalar
        </button>
      </>}>
      <div className="flex flex-col gap-4">
        {alvo.evento.detento && <p className="font-body-md text-body-md"><strong>{alvo.evento.detento}</strong> · prontuário {alvo.evento.prontuario}{alvo.evento.setor ? ` · ${alvo.evento.setor}` : ''}</p>}
        <Alerta>{erro}</Alerta>
        <div className="flex flex-wrap gap-x-6 gap-y-3 items-center">
          <div className="flex flex-wrap items-center gap-2">
            <span className="rotulo">De folga no</span>
            {[...PLANTOES, { valor: 'SEM', rotulo: 'Sem plantão' }].map((p) => (
              <label key={p.valor} className="inline-flex items-center gap-1.5 font-body-md text-body-md">
                <input type="checkbox" checked={filtro.plantoes.includes(p.valor)} onChange={() => setFiltro({ ...filtro, plantoes: alternar(filtro.plantoes, p.valor) })} /> {p.rotulo}
              </label>
            ))}
          </div>
          {custodia && (
            <div className="flex flex-wrap items-center gap-2">
              <span className="rotulo">Regiões</span>
              {regioes.filter((r) => r.ativo).map((r) => (
                <label key={r.id} className="inline-flex items-center gap-1.5 font-body-md text-body-md">
                  <input type="checkbox" checked={filtro.regiaoIds.includes(r.id)} onChange={() => setFiltro({ ...filtro, regiaoIds: alternar(filtro.regiaoIds, r.id) })} /> {r.nome}
                </label>
              ))}
              {!filtro.regiaoIds.length && <span className="font-label-md text-label-md text-on-surface-variant">(padrão: região do hospital{alvo.evento.regiao ? `, ${alvo.evento.regiao}` : ''})</span>}
            </div>
          )}
          <label className="inline-flex items-center gap-1.5 font-body-md text-body-md">
            <input type="checkbox" checked={filtro.incluirBloqueados} onChange={(e) => setFiltro({ ...filtro, incluirBloqueados: e.target.checked })} /> Mostrar bloqueados
          </label>
        </div>
        {!lista ? <Carregando /> : !lista.length ? <Vazio icone="person_off" texto="Ninguém lançou data para este dia e turno com esses filtros." /> : (
          <div className="overflow-x-auto max-h-[50vh] border border-outline-variant rounded-lg">
            <table className="tabela">
              <thead><tr><th /><th className="text-right" title="PJES no mês">Ranking</th><th>Policial</th><th>Lotação</th><th>Plantão</th><th>{custodia ? 'Regiões' : 'Fóruns'}</th><th>Lançou em</th></tr></thead>
              <tbody>
                {lista.map((c) => {
                  const bloqueado = !!c.bloqueadoAte;
                  return (
                    <tr key={c.servidorId} className={bloqueado ? 'opacity-50' : ''}>
                      <td><input type="checkbox" aria-label={`Marcar ${c.nome}`} disabled={bloqueado} checked={marcados.includes(c.servidorId)} onChange={() => setMarcados(alternar(marcados, c.servidorId))} /></td>
                      <td className="text-right tabular font-semibold">{c.ranking}{c.acimaDoTeto && <span className="ml-1"><Selo cor="vermelho">no teto</Selo></span>}</td>
                      <td><span className="font-semibold">{c.nome}</span><div className="font-label-md text-label-md text-on-surface-variant">{c.matricula ? `Mat. ${c.matricula}` : ''}{c.telefone ? ` · ${c.telefone}` : ''}</div>
                        {bloqueado && <Selo cor="vermelho">Bloqueado até {fmtData(c.bloqueadoAte)}</Selo>}</td>
                      <td>{c.unidade || '—'}</td>
                      <td className="whitespace-nowrap">{rotuloPlantao(c.plantao)}</td>
                      <td className="max-w-[220px]">{(custodia ? c.regioes : c.foruns).join(', ') || 'Qualquer'}</td>
                      <td className="whitespace-nowrap font-label-md text-label-md text-on-surface-variant">{fmtDataHora(c.disponivelDesde)}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
        {passa && (
          <div className="rounded-lg border border-status-warning/50 bg-status-warning/15 p-3 flex flex-col gap-2">
            <label className="inline-flex items-center gap-2 font-body-md text-body-md">
              <input type="checkbox" checked={excedente.autorizar} onChange={(e) => setExcedente({ ...excedente, autorizar: e.target.checked })} />
              Autorizar mais de {porTurno} policiais neste turno
            </label>
            {excedente.autorizar && <input className="campo" placeholder="Motivo (ex.: preso de alta periculosidade)" value={excedente.motivo} onChange={(e) => setExcedente({ ...excedente, motivo: e.target.value })} />}
          </div>
        )}
      </div>
    </Modal>
  );
}

/** Substituição, falta (bloqueio automático), falta justificada ou cancelamento de uma linha da escala. */
export function Ocorrencia({ item, onFechar, onSalvo }) {
  const avisar = useAviso();
  const vaga = item && !item.servidorId;
  const [form, setForm] = useState({ acao: 'SUBSTITUIR', substituto: null, abrirVaga: false, motivo: '' });
  const [erro, setErro] = useState('');
  useEffect(() => { setForm({ acao: vaga ? 'CANCELAR' : 'SUBSTITUIR', substituto: null, abrirVaga: false, motivo: '' }); setErro(''); }, [item, vaga]);
  if (!item) return null;

  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.post(`/api/escala/${item.id}/ocorrencia`, {
      acao: form.acao, novoServidorId: form.acao === 'CANCELAR' ? null : form.substituto?.id ?? null,
      abrirVaga: form.acao !== 'CANCELAR' && !form.substituto && form.abrirVaga, motivo: form.motivo,
    });
    if (!r.success) { setErro(r.message); return; }
    avisar(r.message);
    onFechar();
    onSalvo();
  };

  const acoes = vaga ? [['CANCELAR', 'Cancelar a vaga']] : [
    ['SUBSTITUIR', 'Substituir (pedido de substituição)'],
    ['FALTA', 'Falta sem justificativa (bloqueia por 15 dias)'],
    ['FALTA_JUSTIFICADA', 'Falta justificada (sem bloqueio)'],
    ['CANCELAR', 'Retirar da escala (dispensa, erro de escala)'],
  ];
  return (
    <Modal aberto titulo={vaga ? 'Vaga emergencial' : `Ocorrência · ${item.policial}`} onFechar={onFechar}
      rodape={<><button type="button" className="btn-secundario" onClick={onFechar}>Voltar</button>
        <button type="submit" form="form-ocorrencia" className="btn-primario"><Icone nome="save" /> Registrar</button></>}>
      <form id="form-ocorrencia" onSubmit={salvar} className="flex flex-col gap-form-element-gap">
        <p className="font-body-md text-body-md">{fmtData(item.data)} · {item.turno === 'DIA' ? 'dia' : 'noite'} · {item.localSigla || item.local}{item.detento ? ` · ${item.detento}` : ''}</p>
        <Alerta>{erro}</Alerta>
        <Alerta tipo="info">O registro não é apagado: fica no histórico com a situação nova e sai do ranking e do pagamento.</Alerta>
        <div className="flex flex-col gap-2">
          {acoes.map(([v, r]) => (
            <label key={v} className="inline-flex items-center gap-2 font-body-md text-body-md">
              <input type="radio" name="acao" checked={form.acao === v} onChange={() => setForm({ ...form, acao: v })} /> {r}
            </label>
          ))}
        </div>
        {form.acao !== 'CANCELAR' && (
          <div className="flex flex-col gap-2 rounded-lg border border-outline-variant p-3">
            <span className="rotulo">Quem fica no lugar</span>
            <AutoComplete id="substituto" valor={form.substituto} onSelecionar={(p) => setForm({ ...form, substituto: p, abrirVaga: false })}
              buscar={buscarPolicial()} placeholder="Policial substituto (nome, matrícula ou CPF)"
              rotuloSelecionado={(p) => `${p.nome}${p.matricula ? ` · Mat. ${p.matricula}` : ''}`}
              renderItem={(p) => <div><div className="font-semibold">{p.nome}</div><div className="font-label-md text-label-md text-on-surface-variant">{p.matricula ? `Mat. ${p.matricula}` : ''}{p.unidade ? ` · ${p.unidade}` : ''}{p.bloqueado ? ' · bloqueado' : ''}</div></div>} />
            {!form.substituto && (
              <label className="inline-flex items-center gap-2 font-body-md text-body-md">
                <input type="checkbox" checked={form.abrirVaga} onChange={(e) => setForm({ ...form, abrirVaga: e.target.checked })} /> Sem substituto: abrir vaga emergencial (já visível aos policiais)
              </label>
            )}
          </div>
        )}
        <Campo rotulo="Motivo *"><input className="campo" required maxLength={500} value={form.motivo} onChange={(e) => setForm({ ...form, motivo: e.target.value })} /></Campo>
      </form>
    </Modal>
  );
}

function Vagas({ alvo, data, onFechar, onSalvo }) {
  const avisar = useAviso();
  const [qtd, setQtd] = useState('1');
  const [excedente, setExcedente] = useState({ autorizar: false, motivo: '' });
  const [erro, setErro] = useState('');
  if (!alvo) return null;
  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.post('/api/escala/vagas', { data, turno: alvo.turno, tipo: alvo.evento.tipo, custodiaId: alvo.evento.custodiaId, localId: alvo.evento.localId,
      quantidade: Number(qtd), autorizarExcedente: excedente.autorizar, motivo: excedente.motivo });
    if (!r.success) { setErro(r.message); return; }
    avisar(r.message);
    onFechar();
    onSalvo();
  };
  return (
    <Modal aberto titulo="Abrir vaga emergencial" onFechar={onFechar}
      rodape={<><button type="button" className="btn-secundario" onClick={onFechar}>Cancelar</button><button type="submit" form="form-vagas" className="btn-primario"><Icone nome="campaign" /> Abrir</button></>}>
      <form id="form-vagas" onSubmit={salvar} className="flex flex-col gap-form-element-gap">
        <p className="font-body-md text-body-md">{alvo.evento.localSigla || alvo.evento.local}{alvo.evento.detento ? ` · ${alvo.evento.detento}` : ''} · {fmtData(data)} · {alvo.turno === 'DIA' ? 'dia' : 'noite'}</p>
        <Alerta>{erro}</Alerta>
        <Alerta tipo="info">A vaga fica oculta até a Central ativar as vagas emergenciais do dia (normalmente depois de publicar a escala).</Alerta>
        <Campo rotulo="Quantidade"><input className="campo tabular" type="number" min={1} max={20} value={qtd} onChange={(e) => setQtd(e.target.value)} /></Campo>
        <label className="inline-flex items-center gap-2"><input type="checkbox" checked={excedente.autorizar} onChange={(e) => setExcedente({ ...excedente, autorizar: e.target.checked })} /> Autorizar além do limite do turno</label>
        {excedente.autorizar && <input className="campo" placeholder="Motivo do excedente" value={excedente.motivo} onChange={(e) => setExcedente({ ...excedente, motivo: e.target.value })} />}
      </form>
    </Modal>
  );
}

function Linha({ item, opera, onOcorrencia }) {
  const ativo = item.situacao === 'ESCALADO';
  return (
    <li className={`flex items-start justify-between gap-2 rounded-lg px-3 py-2 ${ativo ? (item.emergencial ? 'bg-error-container/40' : 'bg-surface-container-low') : 'opacity-60 line-through decoration-1'}`}>
      <div className="min-w-0">
        {item.servidorId ? (
          <>
            <p className="font-body-md text-body-md font-semibold truncate">{item.policial}</p>
            <p className="font-label-md text-label-md text-on-surface-variant">
              {item.matricula ? `Mat. ${item.matricula}` : ''}{item.lotacaoPolicial ? ` · ${item.lotacaoPolicial}` : ''}{item.plantao ? ` · ${rotuloPlantao(item.plantao)}` : ''}
            </p>
          </>
        ) : <p className="font-body-md text-body-md font-semibold">Vaga emergencial</p>}
        <div className="flex flex-wrap gap-1 mt-1 no-underline">
          {(!ativo || !item.servidorId) && <SeloEscala item={item} />}
          {item.emergencial && item.servidorId && <Selo cor="vermelho">Emergencial</Selo>}
          {item.excedente && <Selo cor="amarelo">Excedente</Selo>}
          {item.substitutoDeId && <Selo>Substituto</Selo>}
        </div>
        {!ativo && item.motivo && <p className="font-label-md text-label-md text-on-surface-variant mt-1">{item.motivo}</p>}
      </div>
      {opera && ativo && (
        <button type="button" className="btn-icone !p-1 shrink-0" aria-label={`Ocorrência de ${item.policial || 'vaga'}`} title="Substituir, falta ou retirar" onClick={() => onOcorrencia(item)}>
          <Icone nome="more_vert" />
        </button>
      )}
    </li>
  );
}

function Evento({ evento, porTurno, opera, historico, onEscalar, onVaga, onOcorrencia }) {
  const custodia = evento.tipo === 'CUSTODIA';
  return (
    <section className="cartao p-padding-card">
      <div className="flex flex-wrap items-start justify-between gap-2 mb-3">
        <div>
          <h3 className="font-body-lg text-body-lg font-semibold">{evento.localSigla ? `${evento.localSigla} · ${evento.local}` : evento.local}</h3>
          {custodia && (
            <p className="font-body-md text-body-md text-on-surface-variant">
              <Link className="hover:underline font-semibold text-on-surface" to={`/custodias/${evento.custodiaId}`}>{evento.detento}</Link> · prontuário {evento.prontuario}
              {evento.unidadeDetento ? ` · ${evento.unidadeDetento}` : ''}{evento.setor ? ` · ${evento.setor}` : ''}
              {evento.situacaoCustodia !== 'INTERNADO' && <span className="ml-2"><Selo cor="vermelho">Saiu do hospital</Selo></span>}
            </p>
          )}
        </div>
      </div>
      <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
        {TURNOS.map(([chave, turno, rotulo]) => {
          const linhas = evento[chave].filter((l) => historico || l.situacao === 'ESCALADO');
          const ocupados = evento[chave].filter((l) => l.situacao === 'ESCALADO').length;
          const falta = custodia ? Math.max(porTurno - ocupados, 0) : 0;
          return (
            <div key={turno}>
              <div className="flex items-center justify-between mb-2">
                <span className="rotulo">{rotulo}{custodia ? ` · ${ocupados}/${porTurno}` : ` · ${ocupados}`}</span>
                {opera && (
                  <span className="flex gap-1">
                    <button type="button" className="btn-secundario !py-1 !px-2" onClick={() => onEscalar({ evento, turno, ocupados })}><Icone nome="person_add" className="text-base" /> Escalar</button>
                    <button type="button" className="btn-secundario !py-1 !px-2" title="Abrir vaga emergencial" onClick={() => onVaga({ evento, turno })}><Icone nome="campaign" className="text-base" /> Vaga</button>
                  </span>
                )}
              </div>
              <ul className="flex flex-col gap-1.5">
                {linhas.map((l) => <Linha key={l.id} item={l} opera={opera} onOcorrencia={onOcorrencia} />)}
                {Array.from({ length: falta }).map((_, i) => (
                  <li key={`f${i}`} className="rounded-lg border border-dashed border-outline-variant px-3 py-2 font-body-md text-body-md text-on-surface-variant">Posto livre</li>
                ))}
                {!linhas.length && !falta && <li className="font-body-md text-body-md text-on-surface-variant">Ninguém escalado.</li>}
              </ul>
            </div>
          );
        })}
      </div>
    </section>
  );
}

export default function Escala() {
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const [data, setData] = useState(isoMais(1));
  const [aba, setAba] = useState('custodias');
  const [historico, setHistorico] = useState(false);
  const { dados, carregando, erro, recarregar } = useDados('/api/escala/dia', { data });
  const [escalando, setEscalando] = useState(null);
  const [abrindoVaga, setAbrindoVaga] = useState(null);
  const [ocorrencia, setOcorrencia] = useState(null);

  const publicar = async (tipo, publicada) => {
    const r = publicada
      ? (window.confirm('Despublicar? Os policiais deixam de ver esta escala.') ? await api.del(`/api/escala/publicacoes?data=${data}&tipo=${tipo}`) : null)
      : await api.post('/api/escala/publicacoes', { data, tipos: [tipo] });
    if (!r) return;
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    recarregar();
  };
  const ativarVagas = async (ativa) => {
    const r = await api.put('/api/escala/vagas/ativacao', { data, ativa });
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    recarregar();
  };

  const eventos = dados ? (aba === 'custodias' ? dados.custodias : dados.apresentacoes) : [];
  return (
    <>
      <CabecalhoPagina titulo="Escala"
        subtitulo="Monte a escala do dia a partir das datas lançadas pelos policiais, publique para eles e ative as vagas emergenciais. Nada é apagado: substituições e faltas ficam no histórico." />
      <div className="cartao p-4 mb-4 flex flex-wrap items-end gap-3">
        <label className="flex flex-col gap-1.5"><span className="rotulo">Data</span><CampoData value={data} onChange={(e) => e.target.value && setData(e.target.value)} /></label>
        <button type="button" className="btn-secundario" onClick={() => setData(isoMais(0))}>Hoje</button>
        <button type="button" className="btn-secundario" onClick={() => setData(isoMais(1))}>Amanhã</button>
        <a className="btn-secundario" href={`/escala/imprimir?data=${data}`} target="_blank" rel="noreferrer"><Icone nome="print" /> Imprimir / PDF</a>
        <label className="inline-flex items-center gap-2 pb-2 ml-auto"><input type="checkbox" checked={historico} onChange={(e) => setHistorico(e.target.checked)} /> Mostrar substituídos, faltas e retirados</label>
      </div>

      <Alerta className="mb-4">{erro}</Alerta>
      {carregando && !dados ? <Carregando /> : dados && (
        <>
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-gutter-grid mb-4">
            {dados.publicacoes.map((p) => (
              <section key={p.tipo} className="cartao p-4 flex items-center justify-between gap-3">
                <div>
                  <p className="rotulo">{p.tipo === 'CUSTODIA' ? 'Custódias' : 'Apresentações'}</p>
                  {p.publicada ? <p className="font-body-md text-body-md"><Selo cor="verde">Publicada</Selo> <span className="text-on-surface-variant">{fmtDataHora(p.publicadaEm)}</span></p>
                    : <p className="font-body-md text-body-md"><Selo>Não publicada</Selo></p>}
                </div>
                {opera && <button type="button" className={p.publicada ? 'btn-secundario' : 'btn-primario'} onClick={() => publicar(p.tipo, p.publicada)}>
                  <Icone nome={p.publicada ? 'visibility_off' : 'publish'} /> {p.publicada ? 'Despublicar' : 'Publicar'}
                </button>}
              </section>
            ))}
            <section className="cartao p-4 flex items-center justify-between gap-3">
              <div>
                <p className="rotulo">Vagas emergenciais</p>
                <p className="font-body-md text-body-md">{dados.vagasAbertas + dados.vagasAtivas} aberta(s) · {dados.vagasAtivas} visível(is) aos policiais</p>
              </div>
              {opera && (dados.vagasAbertas > 0
                ? <button type="button" className="btn-primario" onClick={() => ativarVagas(true)}><Icone nome="campaign" /> Ativar</button>
                : dados.vagasAtivas > 0 && <button type="button" className="btn-secundario" onClick={() => ativarVagas(false)}><Icone nome="visibility_off" /> Ocultar</button>)}
            </section>
          </div>

          <div className="flex gap-1 mb-4 border-b border-outline-variant" role="tablist">
            {[['custodias', `Custódias (${dados.custodias.length})`], ['apresentacoes', `Apresentações (${dados.apresentacoes.length})`]].map(([v, r]) => (
              <button key={v} type="button" role="tab" aria-selected={aba === v} onClick={() => setAba(v)}
                className={`px-4 py-2.5 -mb-px border-b-2 font-body-md text-body-md ${aba === v ? 'border-primary text-primary font-semibold' : 'border-transparent text-on-surface-variant hover:text-on-surface'}`}>{r}</button>
            ))}
          </div>
          {!eventos.length ? <Vazio icone="event_busy" texto={aba === 'custodias' ? 'Nenhum preso internado (capital) nesta data.' : 'Nenhum fórum ativo.'} /> : (
            <div className="flex flex-col gap-gutter-grid">
              {eventos.map((ev) => (
                <Evento key={`${ev.tipo}${ev.custodiaId || ev.localId}`} evento={ev} porTurno={dados.porTurnoCustodia} opera={opera} historico={historico}
                  onEscalar={setEscalando} onVaga={setAbrindoVaga} onOcorrencia={setOcorrencia} />
              ))}
            </div>
          )}
        </>
      )}
      <Candidatos alvo={escalando} data={data} porTurno={dados?.porTurnoCustodia || 2} onFechar={() => setEscalando(null)} onSalvo={recarregar} />
      <Vagas alvo={abrindoVaga} data={data} onFechar={() => setAbrindoVaga(null)} onSalvo={recarregar} />
      <Ocorrencia item={ocorrencia} onFechar={() => setOcorrencia(null)} onSalvo={recarregar} />
    </>
  );
}
