import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, AutoComplete, CabecalhoPagina, Campo, Carregando, Icone, Modal, Paginacao, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, fmtDataHora, hojeIso } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { SeloEscala, TURNOS, buscarPolicial, inicioMesIso, rotuloTurno } from '../lib/custodia';
import { SeletorMes, mesDe, mesIso } from './Cotas';
import { Ocorrencia } from './Escala';
import { useModalidades } from '../lib/modalidades';

/** Mural oficial. Central publica e exclui; o policial lê (portal). */
export function Avisos({ portal = false }) {
  const perfil = usePerfil();
  const opera = !portal && (perfil === 'ADMIN' || perfil === 'OPERADOR');
  const avisar = useAviso();
  const [filtro, setFiltro] = useState({ busca: '', de: '', ate: '' });
  const [pagina, setPagina] = useState(1);
  const { dados, carregando, erro, recarregar } = useDados(portal ? '/api/portal/avisos' : '/api/avisos', { ...filtro, page: pagina, pageSize: 30 });
  const [texto, setTexto] = useState(null);
  const set = (k) => (e) => { setFiltro({ ...filtro, [k]: e.target.value }); setPagina(1); };

  const publicar = async (e) => {
    e.preventDefault();
    const r = await api.post('/api/avisos', { texto });
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) { setTexto(null); recarregar(); }
  };
  const excluir = async (a) => {
    if (!window.confirm('Excluir este aviso do mural? Ele continua no histórico.')) return;
    const r = await api.del(`/api/avisos/${a.id}`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo="Avisos" subtitulo="Canal oficial da Central de Custódia: altas, óbitos, transferências, dispensas e autorizações."
        acoes={opera && <button type="button" className="btn-primario" onClick={() => setTexto('')}><Icone nome="campaign" /> Novo aviso</button>} />
      <div className="cartao p-4 mb-4 grid grid-cols-1 sm:grid-cols-3 gap-3 items-end">
        <label className="flex flex-col gap-1.5"><span className="rotulo">Buscar</span><input className="campo" value={filtro.busca} onChange={set('busca')} placeholder="Nome do preso, hospital..." /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">De</span><CampoData value={filtro.de} onChange={set('de')} /></label>
        <label className="flex flex-col gap-1.5"><span className="rotulo">Até</span><CampoData value={filtro.ate} min={filtro.de} onChange={set('ate')} /></label>
      </div>
      <Alerta className="mb-4">{erro}</Alerta>
      {carregando && !dados ? <Carregando /> : !dados?.items.length ? <Vazio icone="campaign" texto="Nenhum aviso." /> : (
        <>
          <ul className="flex flex-col gap-2">
            {dados.items.map((a) => (
              <li key={a.id} className="cartao p-4 flex items-start justify-between gap-3">
                <div className="min-w-0">
                  <p className="font-label-md text-label-md text-on-surface-variant mb-1">{fmtDataHora(a.publicadoEm)}{a.publicadoPor ? ` · ${a.publicadoPor}` : ''}</p>
                  <p className="font-body-md text-body-md whitespace-pre-line break-words">{a.texto}</p>
                </div>
                {opera && <button type="button" className="btn-icone hover:!text-error shrink-0" aria-label="Excluir aviso" onClick={() => excluir(a)}><Icone nome="delete" /></button>}
              </li>
            ))}
          </ul>
          <div className="cartao mt-3"><Paginacao pagina={dados.page} totalPaginas={dados.totalPages} totalItens={dados.totalItems} onMudar={setPagina} /></div>
        </>
      )}
      <Modal aberto={texto !== null} titulo="Novo aviso" onFechar={() => setTexto(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setTexto(null)}>Cancelar</button><button type="submit" form="form-aviso" className="btn-primario"><Icone nome="send" /> Publicar</button></>}>
        <form id="form-aviso" onSubmit={publicar}>
          <Campo rotulo="Aviso *"><textarea className="campo min-h-[160px]" required maxLength={4000} autoFocus value={texto || ''} onChange={(e) => setTexto(e.target.value)} /></Campo>
        </form>
      </Modal>
    </>
  );
}

/** Sobreaviso da Central: responsável fora do expediente e ocorrências do plantão, por dia. */
export function Sobreaviso() {
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const [mes, setMes] = useState(mesDe(inicioMesIso()));
  const de = mesIso(mes);
  const ate = (() => { const [a, m] = mes.split('-').map(Number); return new Date(a, m, 0).toISOString().slice(0, 10); })();
  const { dados, carregando, erro, recarregar } = useDados('/api/sobreaviso', { de, ate });
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');
  const [escala, setEscala] = useState(null);
  const [erroEscala, setErroEscala] = useState('');

  const abrirEscala = async () => {
    setErroEscala('');
    const r = await api.get('/api/sobreaviso/informativo', { mes: de });
    if (!r.success) { avisar(r.message, 'erro'); return; }
    setEscala(r.data.dias.map((d) => ({ data: d.data, equipe: d.equipe, fimDeSemana: d.fimDeSemana, responsavel: d.responsavel || '', telefone: d.telefone || '' })));
  };
  const mudarDia = (i, campo, valor) => setEscala(escala.map((d, j) => (j === i ? { ...d, [campo]: valor } : d)));
  // Ao escolher um plantonista já usado no mês, repete o telefone dele.
  const mudarResponsavel = (i, valor) => {
    const conhecido = escala.find((d, j) => j !== i && d.responsavel.trim().toLowerCase() === valor.trim().toLowerCase() && d.telefone);
    setEscala(escala.map((d, j) => (j === i ? { ...d, responsavel: valor, telefone: d.telefone || conhecido?.telefone || '' } : d)));
  };
  const salvarEscala = async (e) => {
    e.preventDefault();
    const r = await api.put('/api/sobreaviso/mes', { mes: de, dias: escala.map(({ data, responsavel, telefone }) => ({ data, responsavel, telefone })) });
    if (!r.success) { setErroEscala(r.message); return; }
    avisar(r.message);
    setEscala(null);
    recarregar();
  };
  const nomesEscala = escala ? [...new Set(escala.map((d) => d.responsavel.trim()).filter(Boolean))] : [];

  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.put('/api/sobreaviso', form);
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };
  const editar = (s) => { setErroForm(''); setForm(s ? { data: s.data, responsavel: s.responsavel, telefone: s.telefone || '', ocorrencias: s.ocorrencias || '' } : { data: hojeIso(), responsavel: '', telefone: '', ocorrencias: '' }); };

  return (
    <>
      <CabecalhoPagina titulo="Sobreaviso" subtitulo="Quem responde pela Central à noite, nos fins de semana e feriados, e o que aconteceu no plantão. O responsável do dia aparece no portal dos policiais."
        acoes={<>
          <button type="button" className="btn-secundario" onClick={() => api.download('/api/sobreaviso/exportar', { de, ate }, `sobreaviso_${mes}.xlsx`)}><Icone nome="download" /> Relatório do mês</button>
          <a className="btn-secundario" href={`/informativo/imprimir?mes=${de}`} target="_blank" rel="noreferrer"><Icone nome="print" /> Informativo</a>
          {opera && <button type="button" className="btn-secundario" onClick={abrirEscala}><Icone nome="edit_calendar" /> Escala do mês</button>}
          {opera && <button type="button" className="btn-primario" onClick={() => editar(null)}><Icone nome="add" /> Registrar</button>}
        </>} />
      <div className="cartao p-4 mb-4"><SeletorMes mes={mes} onChange={setMes} /></div>
      <Alerta className="mb-4">{erro}</Alerta>
      {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="nights_stay" texto="Nenhum sobreaviso registrado neste mês." /> : (
        <ul className="flex flex-col gap-2">
          {dados.map((s) => (
            <li key={s.id} className="cartao p-4 flex items-start justify-between gap-3">
              <div className="min-w-0">
                <p className="font-body-lg text-body-lg font-semibold">{fmtData(s.data)} · {s.responsavel}{s.telefone ? ` · ${s.telefone}` : ''}</p>
                {s.ocorrencias ? <p className="font-body-md text-body-md whitespace-pre-line break-words mt-1">{s.ocorrencias}</p> : <p className="font-body-md text-body-md text-on-surface-variant">Sem ocorrências registradas.</p>}
                <p className="font-label-md text-label-md text-on-surface-variant mt-1">Atualizado por {s.registradoPor} em {fmtDataHora(s.atualizadoEm)}</p>
              </div>
              {opera && <button type="button" className="btn-icone shrink-0" aria-label={`Editar sobreaviso de ${fmtData(s.data)}`} onClick={() => editar(s)}><Icone nome="edit" /></button>}
            </li>
          ))}
        </ul>
      )}
      <Modal aberto={!!form} titulo="Sobreaviso" onFechar={() => setForm(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button><button type="submit" form="form-sobreaviso" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-sobreaviso" onSubmit={salvar} className="grid grid-cols-1 sm:grid-cols-3 gap-form-element-gap">
            <Alerta className="sm:col-span-3">{erroForm}</Alerta>
            <Campo rotulo="Data *"><CampoData required value={form.data} onChange={(e) => setForm({ ...form, data: e.target.value })} /></Campo>
            <Campo rotulo="Responsável *" className="sm:col-span-2"><input className="campo" required maxLength={255} value={form.responsavel} onChange={(e) => setForm({ ...form, responsavel: e.target.value })} /></Campo>
            <Campo rotulo="Telefone" className="sm:col-span-3"><input className="campo" maxLength={30} value={form.telefone} onChange={(e) => setForm({ ...form, telefone: e.target.value })} /></Campo>
            <Campo rotulo="Ocorrências do plantão" className="sm:col-span-3"><textarea className="campo min-h-[160px]" maxLength={8000} value={form.ocorrencias} onChange={(e) => setForm({ ...form, ocorrencias: e.target.value })} placeholder="Horário e o que aconteceu (altas, resgates, faltas, substituições...)" /></Campo>
          </form>
        )}
      </Modal>
      <Modal aberto={!!escala} titulo={`Escala de plantonistas · ${mes.split('-').reverse().join('/')}`} onFechar={() => setEscala(null)} largura="max-w-3xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setEscala(null)}>Cancelar</button><button type="submit" form="form-escala-sobreaviso" className="btn-primario"><Icone nome="save" /> Salvar escala</button></>}>
        {escala && (
          <form id="form-escala-sobreaviso" onSubmit={salvarEscala} className="flex flex-col gap-2">
            <Alerta>{erroEscala}</Alerta>
            <p className="font-body-md text-body-md text-on-surface-variant">Plantonista de cada dia, que aparece no informativo e no portal. As ocorrências já registradas são mantidas. Dia em branco fica sem plantonista.</p>
            <datalist id="plantonistas-mes">{nomesEscala.map((n) => <option key={n} value={n} />)}</datalist>
            <div className="max-h-[60vh] overflow-y-auto">
              <table className="w-full">
                <thead><tr className="text-left font-label-md text-label-md text-on-surface-variant"><th className="py-1 pr-2">Dia</th><th className="py-1 pr-2">Equipe</th><th className="py-1 pr-2">Plantonista</th><th className="py-1">Telefone</th></tr></thead>
                <tbody>
                  {escala.map((d, i) => (
                    <tr key={d.data}>
                      <td className={`py-1 pr-2 whitespace-nowrap font-semibold ${d.fimDeSemana ? 'text-error' : ''}`}>{fmtData(d.data).slice(0, 5)} {new Date(`${d.data}T12:00:00`).toLocaleDateString('pt-BR', { weekday: 'short' })}</td>
                      <td className="py-1 pr-2">{d.equipe || '—'}</td>
                      <td className="py-1 pr-2"><input className="campo" list="plantonistas-mes" maxLength={255} aria-label={`Plantonista de ${fmtData(d.data)}`} value={d.responsavel} onChange={(e) => mudarResponsavel(i, e.target.value)} /></td>
                      <td className="py-1"><input className="campo" maxLength={30} aria-label={`Telefone de ${fmtData(d.data)}`} value={d.telefone} onChange={(e) => mudarDia(i, 'telefone', e.target.value)} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </form>
        )}
      </Modal>
    </>
  );
}

/**
 * Fiscalização das custódias e demais modalidades lançadas direto pela Central (criadas em Modalidades e valores):
 * o policial entra na escala como PJES.
 */
export function Fiscalizacoes() {
  const perfil = usePerfil();
  const avulsas = useModalidades().filter((m) => m.comportamento === 'AVULSO');
  const [modalidade, setModalidade] = useState('');
  const varias = avulsas.length > 1;
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const [mes, setMes] = useState(mesDe(inicioMesIso()));
  const { dados, carregando, erro, recarregar } = useDados('/api/fiscalizacoes', { mes: mesIso(mes), modalidade });
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');
  const [escala, setEscala] = useState(null);
  const [erroEscala, setErroEscala] = useState('');

  const abrirEscala = async () => {
    setErroEscala('');
    const r = await api.get('/api/sobreaviso/informativo', { mes: de });
    if (!r.success) { avisar(r.message, 'erro'); return; }
    setEscala(r.data.dias.map((d) => ({ data: d.data, equipe: d.equipe, fimDeSemana: d.fimDeSemana, responsavel: d.responsavel || '', telefone: d.telefone || '' })));
  };
  const mudarDia = (i, campo, valor) => setEscala(escala.map((d, j) => (j === i ? { ...d, [campo]: valor } : d)));
  // Ao escolher um plantonista já usado no mês, repete o telefone dele.
  const mudarResponsavel = (i, valor) => {
    const conhecido = escala.find((d, j) => j !== i && d.responsavel.trim().toLowerCase() === valor.trim().toLowerCase() && d.telefone);
    setEscala(escala.map((d, j) => (j === i ? { ...d, responsavel: valor, telefone: d.telefone || conhecido?.telefone || '' } : d)));
  };
  const salvarEscala = async (e) => {
    e.preventDefault();
    const r = await api.put('/api/sobreaviso/mes', { mes: de, dias: escala.map(({ data, responsavel, telefone }) => ({ data, responsavel, telefone })) });
    if (!r.success) { setErroEscala(r.message); return; }
    avisar(r.message);
    setEscala(null);
    recarregar();
  };
  const nomesEscala = escala ? [...new Set(escala.map((d) => d.responsavel.trim()).filter(Boolean))] : [];
  const [ocorrencia, setOcorrencia] = useState(null);

  const salvar = async (e) => {
    e.preventDefault();
    if (!form.policial) { setErroForm('Escolha o fiscal.'); return; }
    const r = await api.post('/api/fiscalizacoes', { data: form.data, turno: form.turno, servidorId: form.policial.id, motivo: form.motivo, modalidade: form.modalidade });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo={varias ? 'Fiscalização e outras modalidades' : 'Fiscalização'}
        subtitulo={varias ? 'PJES lançados direto pela Central: fiscalização das custódias e as modalidades criadas pela administração.' : 'Fiscais das custódias por data, com os locais visitados e o resultado. A fiscalização conta como PJES para o fiscal.'}
        acoes={opera && <button type="button" className="btn-primario" onClick={() => { setErroForm(''); setForm({ data: hojeIso(), turno: 'DIA', policial: null, motivo: '', modalidade: modalidade || 'FISCALIZACAO' }); }}><Icone nome="add" /> {varias ? 'Lançar PJES' : 'Lançar fiscalização'}</button>} />
      <div className="cartao p-4 mb-4 flex flex-wrap items-end gap-4">
        <SeletorMes mes={mes} onChange={setMes} />
        {varias && (
          <label className="flex flex-col gap-1.5"><span className="rotulo">Modalidade</span>
            <select className="campo !w-64" value={modalidade} onChange={(e) => setModalidade(e.target.value)}>
              <option value="">Todas</option>{avulsas.map((m) => <option key={m.codigo} value={m.codigo}>{m.nome}{m.ativa ? '' : ' (desativada)'}</option>)}
            </select></label>
        )}
      </div>
      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="policy" texto="Nenhuma fiscalização neste mês." /> : (
          <table className="tabela">
            <thead><tr><th>Data</th><th>Turno</th>{varias && <th>Modalidade</th>}<th>{varias ? 'Policial' : 'Fiscal'}</th><th>{varias ? 'Motivo / resultado' : 'Locais e resultado'}</th><th>Situação</th>{opera && <th />}</tr></thead>
            <tbody>
              {dados.map((f) => (
                <tr key={f.id} className={f.situacao === 'ESCALADO' ? '' : 'opacity-60'}>
                  <td className="tabular whitespace-nowrap">{fmtData(f.data)}</td>
                  <td>{rotuloTurno(f.turno)}</td>
                  {varias && <td>{f.modalidade}</td>}
                  <td><span className="font-semibold">{f.policial}</span>{f.matricula && <div className="font-label-md text-label-md text-on-surface-variant">Mat. {f.matricula}</div>}</td>
                  <td className="max-w-lg break-words whitespace-pre-line">{f.motivo}</td>
                  <td><SeloEscala item={f} /></td>
                  {opera && <td className="text-right">{f.situacao === 'ESCALADO' && <button type="button" className="btn-icone" aria-label="Ocorrência" onClick={() => setOcorrencia(f)}><Icone nome="more_vert" /></button>}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
      <Modal aberto={!!form} titulo={varias ? 'Lançar PJES' : 'Lançar fiscalização'} onFechar={() => setForm(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button><button type="submit" form="form-fisc" className="btn-primario"><Icone nome="save" /> Lançar</button></>}>
        {form && (
          <form id="form-fisc" onSubmit={salvar} className="grid grid-cols-2 gap-form-element-gap">
            <Alerta className="col-span-2">{erroForm}</Alerta>
            {varias && (
              <Campo rotulo="Modalidade *" className="col-span-2">
                <select className="campo" value={form.modalidade} onChange={(e) => setForm({ ...form, modalidade: e.target.value })}>
                  {avulsas.filter((m) => m.ativa).map((m) => <option key={m.codigo} value={m.codigo}>{m.nome}</option>)}
                </select>
              </Campo>
            )}
            <Campo rotulo="Data *"><CampoData required value={form.data} onChange={(e) => setForm({ ...form, data: e.target.value })} /></Campo>
            <Campo rotulo="Turno *"><select className="campo" value={form.turno} onChange={(e) => setForm({ ...form, turno: e.target.value })}>{TURNOS.map((t) => <option key={t.valor} value={t.valor}>{t.rotulo}</option>)}</select></Campo>
            <Campo rotulo={form.modalidade === 'FISCALIZACAO' ? 'Fiscal *' : 'Policial *'} className="col-span-2">
              <AutoComplete id="fiscal" valor={form.policial} onSelecionar={(p) => setForm({ ...form, policial: p })} buscar={buscarPolicial()} placeholder="Nome ou matrícula"
                rotuloSelecionado={(p) => `${p.nome}${p.matricula ? ` · Mat. ${p.matricula}` : ''}`}
                renderItem={(p) => <div><div className="font-semibold">{p.nome}</div><div className="font-label-md text-label-md text-on-surface-variant">{p.matricula ? `Mat. ${p.matricula}` : ''}{p.unidade ? ` · ${p.unidade}` : ''}</div></div>} />
            </Campo>
            <Campo rotulo={form.modalidade === 'FISCALIZACAO' ? 'Locais fiscalizados e resultado *' : 'Motivo *'} className="col-span-2"><textarea className="campo min-h-[120px]" required maxLength={1000} value={form.motivo} onChange={(e) => setForm({ ...form, motivo: e.target.value })} placeholder="Ex.: HR e HGV, postos completos; HOF sem o 2º policial na noite" /></Campo>
          </form>
        )}
      </Modal>
      <Ocorrencia item={ocorrencia} onFechar={() => setOcorrencia(null)} onSalvo={recarregar} />
    </>
  );
}

