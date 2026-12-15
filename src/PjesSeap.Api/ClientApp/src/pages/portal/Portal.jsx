import React, { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import api, { getUsuario } from '@seap/api';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { SeloEscala, TIPOS_EVENTO, descreverEvento, isoMais, rotuloPlantao, rotuloTurno } from '../../lib/custodia';
import { SeletorPeriodo, descreverPeriodo, periodoInicial } from '../../lib/periodo';
import { pluralModalidade, useModalidades } from '../../lib/modalidades';

const SEMANA = ['dom', 'seg', 'ter', 'qua', 'qui', 'sex', 'sáb'];
const diaSemana = (iso) => SEMANA[new Date(`${iso}T12:00:00`).getDay()];

/** Cartão de uma escala do policial (celular primeiro). */
function CartaoEscala({ e, acao }) {
  return (
    <li className={`cartao p-4 flex items-start justify-between gap-3 ${e.situacao !== 'ESCALADO' ? 'opacity-60' : ''}`}>
      <div className="min-w-0">
        <p className="font-body-lg text-body-lg font-semibold">{fmtData(e.data)} <span className="text-on-surface-variant font-normal">({diaSemana(e.data)}) · {rotuloTurno(e.turno)}</span></p>
        <p className="font-body-md text-body-md">{descreverEvento(e)}</p>
        {e.prontuario && <p className="font-label-md text-label-md text-on-surface-variant">Prontuário {e.prontuario}</p>}
        <div className="flex flex-wrap gap-1 mt-1">
          {e.situacao !== 'ESCALADO' && <SeloEscala item={e} />}
          {e.emergencial && <Selo cor="vermelho">Vaga emergencial</Selo>}
        </div>
      </div>
      {acao}
    </li>
  );
}

export function PortalInicio() {
  const avisar = useAviso();
  const { dados: d, carregando, erro, recarregar } = useDados('/api/portal/inicio');
  const plantao = useDados('/api/portal/sobreaviso').dados;
  const avisos = useDados('/api/portal/avisos', { pageSize: 3 }).dados;
  const vagas = useDados('/api/portal/vagas').dados;
  const [setor, setSetor] = useState(null);
  const salvarSetor = async (e) => {
    e.preventDefault();
    const r = await api.put(`/api/portal/custodias/${setor.custodiaId}/setor`, { setor: setor.valor });
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) { setSetor(null); recarregar(); }
  };
  if (carregando && !d) return <Carregando />;
  if (!d) return <Alerta>{erro}</Alerta>;
  return (
    <>
      <CabecalhoPagina titulo={`Olá, ${d.nome.split(' ')[0]}`}
        subtitulo={[d.matricula && `Mat. ${d.matricula}`, d.unidade, d.plantao && rotuloPlantao(d.plantao)].filter(Boolean).join(' · ')} />
      {d.bloqueadoAte && <Alerta tipo="aviso" className="mb-4">Você está bloqueado para a escala até {fmtData(d.bloqueadoAte)}. Ainda pode assumir vagas emergenciais.</Alerta>}
      <div className="grid grid-cols-2 gap-gutter-grid mb-gutter-grid">
        <section className="cartao p-padding-card">
          <p className="rotulo">PJES neste mês</p>
          <p className={`font-headline-lg text-headline-lg tabular ${d.pjesNoMes >= d.tetoMes ? 'text-error' : 'text-primary'}`}>{d.pjesNoMes}<span className="text-on-surface-variant font-body-lg text-body-lg"> / {d.tetoMes}</span></p>
        </section>
        <Link to="/portal/vagas" className="cartao p-padding-card hover:border-primary">
          <p className="rotulo">Vagas emergenciais</p>
          <p className={`font-headline-lg text-headline-lg tabular ${d.vagasAbertas ? 'text-error' : 'text-on-surface-variant'}`}>{d.vagasAbertas}</p>
          <p className="font-label-md text-label-md text-on-surface-variant">{d.vagasAbertas ? 'Toque para ver e assumir' : 'Nenhuma aberta agora'}</p>
        </Link>
      </div>

      {vagas?.length > 0 && (
        <section className="mb-gutter-grid">
          <div className="flex items-center justify-between mb-2">
            <h3 className="font-body-lg text-body-lg font-semibold">Vagas emergenciais abertas</h3>
            <Link to="/portal/vagas" className="font-label-md text-label-md text-primary font-semibold hover:underline">Ver e assumir</Link>
          </div>
          <ul className="flex flex-col gap-2">
            {vagas.slice(0, 3).map((v) => <CartaoEscala key={v.id} e={v} acao={<Link to="/portal/vagas" className="btn-primario shrink-0"><Icone nome="front_hand" /> Assumir</Link>} />)}
          </ul>
        </section>
      )}

      {d.custodiasAgora.length > 0 && (
        <section className="mb-gutter-grid">
          <h3 className="font-body-lg text-body-lg font-semibold mb-2">Você está na custódia agora</h3>
          <ul className="flex flex-col gap-2">
            {d.custodiasAgora.map((e) => (
              <CartaoEscala key={e.id} e={e} acao={<button type="button" className="btn-secundario shrink-0" onClick={() => setSetor({ custodiaId: e.custodiaId, valor: '', detento: e.detento })}><Icone nome="edit_location_alt" /> Setor</button>} />
            ))}
          </ul>
        </section>
      )}

      <section className="mb-gutter-grid">
        <div className="flex items-center justify-between mb-2">
          <h3 className="font-body-lg text-body-lg font-semibold">Próximas escalas</h3>
          <Link to="/portal/escalas" className="font-label-md text-label-md text-primary font-semibold hover:underline">Ver todas</Link>
        </div>
        {!d.proximas.length ? <Vazio icone="event_available" texto="Nenhuma escala publicada para você." acao={<Link to="/portal/datas" className="btn-primario">Lançar datas</Link>} /> : (
          <ul className="flex flex-col gap-2">{d.proximas.map((e) => <CartaoEscala key={e.id} e={e} />)}</ul>
        )}
      </section>
      <section className="mb-gutter-grid">
        <h3 className="font-body-lg text-body-lg font-semibold mb-2">Meus PJES</h3>
        <MeusPjes compacto />
      </section>
      {avisos?.items.length > 0 && (
        <section className="mb-gutter-grid">
          <div className="flex items-center justify-between mb-2">
            <h3 className="font-body-lg text-body-lg font-semibold">Avisos da Central</h3>
            <Link to="/portal/avisos" className="font-label-md text-label-md text-primary font-semibold hover:underline">Ver todos</Link>
          </div>
          <ul className="flex flex-col gap-2">
            {avisos.items.map((a) => (
              <li key={a.id} className="cartao p-4"><p className="font-label-md text-label-md text-on-surface-variant">{new Date(a.publicadoEm).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })}</p>
                <p className="font-body-md text-body-md whitespace-pre-line line-clamp-4">{a.texto}</p></li>
            ))}
          </ul>
        </section>
      )}
      {plantao && (
        <section className="cartao p-padding-card mb-gutter-grid flex items-center gap-3">
          <Icone nome="support_agent" className="text-3xl text-primary" />
          <div><p className="rotulo">Sobreaviso da Central hoje</p><p className="font-body-lg text-body-lg font-semibold">{plantao.responsavel}</p>
            {plantao.telefone && <a className="font-body-md text-body-md text-primary font-semibold" href={`tel:${plantao.telefone.replace(/\D/g, '')}`}>{plantao.telefone}</a>}</div>
        </section>
      )}
      {d.unidadeSupervisor && (
        <Link to="/portal/reforcos" className="cartao p-padding-card flex items-center gap-3 hover:border-primary">
          <Icone nome="group_add" className="text-3xl text-primary" />
          <div><p className="font-body-lg text-body-lg font-semibold">Reforços da {d.unidadeSupervisorNome}</p><p className="font-body-md text-body-md text-on-surface-variant">Lançar reforços e ver o saldo da cota.</p></div>
        </Link>
      )}
      <Modal aberto={!!setor} titulo="Informar setor" onFechar={() => setSetor(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setSetor(null)}>Cancelar</button><button type="submit" form="form-setor" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {setor && (
          <form id="form-setor" onSubmit={salvarSetor} className="flex flex-col gap-form-element-gap">
            <p className="font-body-md text-body-md"><strong>{setor.detento}</strong></p>
            <Campo rotulo="Setor onde o preso está agora *"><input className="campo" required autoFocus maxLength={255} value={setor.valor} onChange={(e) => setSetor({ ...setor, valor: e.target.value })} placeholder="Ex.: 4º andar, enfermaria 414, leito A" /></Campo>
          </form>
        )}
      </Modal>
    </>
  );
}

/** Agenda dos próximos dias: o policial marca turnos de custódia (por região) e de apresentação (por fórum). */
export function LancarDatas() {
  const avisar = useAviso();
  const opcoes = useDados('/api/portal/opcoes').dados;
  const atuais = useDados('/api/portal/disponibilidades');
  const [marcas, setMarcas] = useState(null); // chave "data|turno|tipo" -> true
  const [regioes, setRegioes] = useState([]);
  const [foruns, setForuns] = useState([]);
  const [escalados, setEscalados] = useState({});
  const [salvando, setSalvando] = useState(false);
  const [erro, setErro] = useState('');

  useEffect(() => {
    if (!atuais.dados) return;
    const m = {};
    const esc = {};
    atuais.dados.forEach((d) => { m[`${d.data}|${d.turno}|${d.tipo}`] = true; if (d.escalado) esc[`${d.data}|${d.turno}`] = true; });
    setMarcas(m);
    setEscalados(esc);
    const c = atuais.dados.find((d) => d.tipo === 'CUSTODIA');
    const a = atuais.dados.find((d) => d.tipo === 'APRESENTACAO');
    setRegioes(c?.regiaoIds || []);
    setForuns(a?.forumIds || []);
  }, [atuais.dados]);

  const dias = useMemo(() => {
    if (!opcoes) return [];
    const out = [];
    for (let d = new Date(`${opcoes.hoje}T12:00:00`); d <= new Date(`${opcoes.ate}T12:00:00`); d.setDate(d.getDate() + 1)) out.push(d.toISOString().slice(0, 10));
    return out;
  }, [opcoes]);

  if (!opcoes || !marcas) return <Carregando />;
  const alternar = (lista, v) => (lista.includes(v) ? lista.filter((x) => x !== v) : [...lista, v]);
  const marcar = (k) => setMarcas({ ...marcas, [k]: !marcas[k] });
  const qtd = Object.values(marcas).filter(Boolean).length;

  const salvar = async () => {
    setErro('');
    const itens = Object.entries(marcas).filter(([, v]) => v).map(([k]) => {
      const [data, turno, tipo] = k.split('|');
      return { data, turno, tipo, regiaoIds: tipo === 'CUSTODIA' ? regioes : [], forumIds: tipo === 'APRESENTACAO' ? foruns : [] };
    });
    setSalvando(true);
    const r = await api.put('/api/portal/disponibilidades', { itens });
    setSalvando(false);
    if (!r.success) { setErro(r.message); window.scrollTo({ top: 0, behavior: 'smooth' }); return; }
    avisar(`Datas salvas: ${r.data.incluidas} nova(s), ${r.data.alteradas} alterada(s), ${r.data.retiradas} retirada(s).`);
    atuais.recarregar();
  };

  const Botao = ({ data, turno, tipo }) => {
    const k = `${data}|${turno}|${tipo}`;
    const on = !!marcas[k];
    const travado = on && escalados[`${data}|${turno}`];
    return (
      <button type="button" aria-pressed={on} disabled={travado} onClick={() => marcar(k)} title={travado ? 'Você já está escalado neste turno' : undefined}
        className={`rounded-lg border px-2 py-2 font-label-md text-label-md transition-colors ${on ? 'bg-primary text-on-primary border-primary' : 'border-outline-variant text-on-surface-variant hover:bg-surface-container-high'} ${travado ? 'opacity-70 cursor-not-allowed' : ''}`}>
        {rotuloTurno(turno)}
      </button>
    );
  };

  return (
    <>
      <CabecalhoPagina titulo="Lançar datas" subtitulo={`Marque os turnos em que você pode trabalhar até ${fmtData(opcoes.ate)}. Só é escalado quem lança data. Lembre de salvar no final.`} />
      <Alerta className="mb-4">{erro}</Alerta>
      <section className="cartao p-padding-card mb-4 grid grid-cols-1 md:grid-cols-2 gap-4">
        <div>
          <p className="rotulo mb-2">Custódia: regiões em que aceita trabalhar</p>
          <div className="flex flex-wrap gap-2">
            {opcoes.regioes.map((r) => (
              <label key={r.id} className="inline-flex items-center gap-1.5 font-body-md text-body-md"><input type="checkbox" checked={regioes.includes(r.id)} onChange={() => setRegioes(alternar(regioes, r.id))} /> {r.nome}</label>
            ))}
          </div>
        </div>
        <div>
          <p className="rotulo mb-2">Apresentação: fóruns</p>
          <div className="flex flex-wrap gap-2">
            {opcoes.foruns.map((f) => (
              <label key={f.id} className="inline-flex items-center gap-1.5 font-body-md text-body-md"><input type="checkbox" checked={foruns.includes(f.id)} onChange={() => setForuns(alternar(foruns, f.id))} /> {f.nome}</label>
            ))}
          </div>
        </div>
      </section>
      <ul className="flex flex-col gap-2 mb-24">
        {dias.map((data) => (
          <li key={data} className="cartao px-4 py-3 grid grid-cols-[5.5rem_1fr] sm:grid-cols-[7rem_1fr_1fr] items-center gap-3">
            <div><p className="font-body-md text-body-md font-semibold tabular">{fmtData(data).slice(0, 5)}</p><p className="font-label-md text-label-md text-on-surface-variant">{diaSemana(data)}</p></div>
            <div className="flex items-center gap-2"><span className="font-label-md text-label-md text-on-surface-variant w-20">Custódia</span><Botao data={data} turno="DIA" tipo="CUSTODIA" /><Botao data={data} turno="NOITE" tipo="CUSTODIA" /></div>
            <div className="flex items-center gap-2 col-start-2 sm:col-start-auto"><span className="font-label-md text-label-md text-on-surface-variant w-20">Apresentação</span><Botao data={data} turno="DIA" tipo="APRESENTACAO" /><Botao data={data} turno="NOITE" tipo="APRESENTACAO" /></div>
          </li>
        ))}
      </ul>
      <div className="fixed bottom-0 left-0 right-0 lg:left-[272px] z-30 bg-surface/95 backdrop-blur border-t border-outline-variant px-4 py-3 flex items-center justify-between gap-3">
        <span className="font-body-md text-body-md">{qtd} turno{qtd === 1 ? '' : 's'} marcado{qtd === 1 ? '' : 's'}</span>
        <button type="button" className="btn-primario" disabled={salvando} onClick={salvar}><Icone nome="save" /> {salvando ? 'Salvando...' : 'Salvar datas'}</button>
      </div>
    </>
  );
}

export function Vagas() {
  const avisar = useAviso();
  const { dados, carregando, erro, recarregar } = useDados('/api/portal/vagas');
  const assumir = async (v) => {
    if (!window.confirm(`Assumir a vaga de ${fmtData(v.data)} (${rotuloTurno(v.turno).toLowerCase()}) · ${descreverEvento(v)}?`)) return;
    const r = await api.post(`/api/portal/vagas/${v.id}/assumir`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    recarregar();
  };
  return (
    <>
      <CabecalhoPagina titulo="Vagas emergenciais" subtitulo="Vagas abertas pela Central por falta de voluntários. Quem assumir primeiro entra direto na escala." />
      <Alerta className="mb-4">{erro}</Alerta>
      {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="campaign" texto="Nenhuma vaga emergencial aberta agora." /> : (
        <ul className="flex flex-col gap-2">
          {dados.map((v) => <CartaoEscala key={v.id} e={v} acao={<button type="button" className="btn-primario shrink-0" onClick={() => assumir(v)}><Icone nome="front_hand" /> Assumir</button>} />)}
        </ul>
      )}
    </>
  );
}

/**
 * PJES do policial num período (mês, ano ou de/até), separados por modalidade. Usado no início (compacto, com
 * link para a tela completa) e em "Minhas escalas".
 */
function MeusPjes({ compacto = false }) {
  const [periodo, setPeriodo] = useState(periodoInicial);
  const [tipo, setTipo] = useState('');
  const modalidades = useModalidades();
  const { dados, carregando, erro } = useDados('/api/portal/escalas', { de: periodo.de, ate: periodo.ate });
  const realizadas = (dados || []).filter((e) => e.situacao === 'ESCALADO');
  const porTipo = realizadas.reduce((m, e) => ({ ...m, [e.tipo]: (m[e.tipo] || 0) + 1 }), {});
  const lista = (dados || []).filter((e) => !tipo || e.tipo === tipo);
  const visiveis = compacto ? lista.slice(0, 5) : lista;
  const Chip = ({ valor, rotulo, n }) => (
    <button type="button" aria-pressed={tipo === valor} onClick={() => setTipo(valor)}
      className={`rounded-full border px-3 py-1 font-label-md text-label-md ${tipo === valor ? 'bg-primary text-on-primary border-primary' : 'border-outline-variant text-on-surface-variant hover:bg-surface-container-high'}`}>
      {rotulo} <span className="tabular font-semibold">{n}</span>
    </button>
  );
  return (
    <>
      <div className="cartao p-4 mb-3"><SeletorPeriodo valor={periodo} onChange={setPeriodo} /></div>
      <Alerta className="mb-3">{erro}</Alerta>
      {dados && (
        <>
          <p className="font-body-md text-body-md mb-2"><strong className="tabular">{realizadas.length}</strong> PJES trabalhados em {descreverPeriodo(periodo)}</p>
          <div className="flex flex-wrap gap-2 mb-3" role="group" aria-label="Modalidade">
            <Chip valor="" rotulo="Todos" n={realizadas.length} />
            {modalidades.filter((m) => m.ativa || porTipo[m.codigo]).map((m) => <Chip key={m.codigo} valor={m.codigo} rotulo={pluralModalidade(modalidades, m.codigo)} n={porTipo[m.codigo] || 0} />)}
          </div>
        </>
      )}
      {carregando && !dados ? <Carregando /> : !lista.length ? <Vazio icone="fact_check" texto="Nenhum PJES no período." /> : (
        <>
          <ul className="flex flex-col gap-2">{visiveis.map((e) => <CartaoEscala key={e.id} e={e} />)}</ul>
          {compacto && lista.length > visiveis.length && (
            <Link to="/portal/escalas" className="inline-block mt-2 font-label-md text-label-md text-primary font-semibold hover:underline">Ver os {lista.length} lançamentos</Link>
          )}
        </>
      )}
    </>
  );
}

export function MinhasEscalas() {
  return (
    <>
      <CabecalhoPagina titulo="Minhas escalas" subtitulo="Custódias, apresentações e reforços em que você foi escalado, por mês, ano ou período." />
      <MeusPjes />
    </>
  );
}

/** Escala publicada do dia (custódias e apresentações), como os policiais veem. */
export function EscalaPublicada() {
  const [data, setData] = useState(isoMais(1));
  const { dados, carregando, erro } = useDados('/api/portal/escala-publicada', { data });
  const eu = getUsuario()?.matricula;
  const eventos = dados ? [...dados.apresentacoes, ...dados.custodias] : [];
  return (
    <>
      <CabecalhoPagina titulo="Escala publicada" subtitulo="A escala do dia depois de publicada pela Central (normalmente às 16h da véspera)." />
      <div className="cartao p-4 mb-4 flex flex-wrap items-end gap-3">
        <label className="flex flex-col gap-1.5"><span className="rotulo">Data</span><CampoData value={data} onChange={(e) => e.target.value && setData(e.target.value)} /></label>
        <button type="button" className="btn-secundario" onClick={() => setData(isoMais(0))}>Hoje</button>
        <button type="button" className="btn-secundario" onClick={() => setData(isoMais(1))}>Amanhã</button>
        <a className="btn-secundario" href={`/portal/escala/imprimir?data=${data}`} target="_blank" rel="noreferrer"><Icone nome="print" /> PDF</a>
      </div>
      <Alerta className="mb-4">{erro}</Alerta>
      {carregando && !dados ? <Carregando /> : !eventos.length ? <Vazio icone="calendar_month" texto="A escala deste dia ainda não foi publicada." /> : (
        <div className="flex flex-col gap-3">
          {eventos.map((ev) => (
            <section key={`${ev.tipo}${ev.custodiaId || ev.localId}`} className="cartao p-padding-card">
              <h3 className="font-body-lg text-body-lg font-semibold">{TIPOS_EVENTO[ev.tipo]} · {ev.localSigla || ev.local}</h3>
              {ev.detento && <p className="font-body-md text-body-md text-on-surface-variant">{ev.detento} · prontuário {ev.prontuario}{ev.setor ? ` · ${ev.setor}` : ''}</p>}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 mt-3">
                {[['dia', 'Dia'], ['noite', 'Noite']].map(([k, r]) => (
                  <div key={k}>
                    <p className="rotulo mb-1">{r}</p>
                    {!ev[k].length ? <p className="font-body-md text-body-md text-on-surface-variant">—</p> : (
                      <ul className="flex flex-col gap-1">
                        {ev[k].map((l) => (
                          <li key={l.id} className={`font-body-md text-body-md ${l.matricula && l.matricula === eu ? 'font-bold text-primary' : ''}`}>
                            {l.servidorId ? `${l.policial}${l.lotacaoPolicial ? ` (${l.lotacaoPolicial})` : ''}` : <Selo cor="amarelo">Vaga emergencial</Selo>}
                            {l.emergencial && l.servidorId && <span className="ml-1"><Selo cor="vermelho">Emergencial</Selo></span>}
                          </li>
                        ))}
                      </ul>
                    )}
                  </div>
                ))}
              </div>
            </section>
          ))}
        </div>
      )}
    </>
  );
}

