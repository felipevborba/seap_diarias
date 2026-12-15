import React, { useMemo, useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import { useDados, useUnidades } from '@seap/lib/useDados';

/**
 * Gerências da SEAP e suas unidades prisionais, para filtrar e agrupar os relatórios do PJES. Uma unidade fica em
 * uma gerência só: ao marcá-la aqui, ela sai da gerência anterior.
 */
export default function Gerencias() {
  const admin = usePerfil() === 'ADMIN';
  const avisar = useAviso();
  const unidades = useUnidades();
  const { dados, carregando, erro, recarregar } = useDados('/api/gerencias');
  const [form, setForm] = useState(null);
  const [busca, setBusca] = useState('');
  const [erroForm, setErroForm] = useState('');

  const gerenciaDe = useMemo(() => {
    const m = {};
    (dados || []).forEach((g) => g.unidades.forEach((u) => { m[u.id] = g; }));
    return m;
  }, [dados]);
  const filtradas = unidades.filter((u) => !busca.trim() || u.nome.toLowerCase().includes(busca.trim().toLowerCase()));

  const abrir = (g) => { setErroForm(''); setBusca(''); setForm(g ? { id: g.id, nome: g.nome, sigla: g.sigla || '', ativa: g.ativa, unidadeIds: g.unidades.map((u) => u.id) } : { nome: '', sigla: '', ativa: true, unidadeIds: [] }); };
  const marcar = (id) => setForm({ ...form, unidadeIds: form.unidadeIds.includes(id) ? form.unidadeIds.filter((x) => x !== id) : [...form.unidadeIds, id] });

  const salvar = async (e) => {
    e.preventDefault();
    const corpo = { nome: form.nome, sigla: form.sigla, ativa: form.ativa, unidadeIds: form.unidadeIds };
    const r = form.id ? await api.put(`/api/gerencias/${form.id}`, corpo) : await api.post('/api/gerencias', corpo);
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };
  const excluir = async (g) => {
    if (!window.confirm(`Excluir a gerência "${g.nome}"? As unidades dela ficam sem gerência.`)) return;
    const r = await api.del(`/api/gerencias/${g.id}`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) recarregar();
  };

  const semGerencia = unidades.filter((u) => !gerenciaDe[u.id]).length;
  return (
    <>
      <CabecalhoPagina titulo="Gerências" subtitulo="Agrupam as unidades prisionais nos relatórios do PJES."
        acoes={admin && <button type="button" className="btn-primario" onClick={() => abrir(null)}><Icone nome="add" /> Nova gerência</button>} />
      <Alerta className="mb-4">{erro}</Alerta>
      {dados && unidades.length > 0 && semGerencia > 0 && <Alerta tipo="info" className="mb-4">{semGerencia} unidade(s) sem gerência: nos relatórios aparecem como "Sem gerência".</Alerta>}
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="account_tree" texto="Nenhuma gerência cadastrada." /> : (
          <div className="overflow-x-auto">
            <table className="tabela">
              <thead><tr><th>Gerência</th><th>Unidades</th><th>Situação</th>{admin && <th />}</tr></thead>
              <tbody>
                {dados.map((g) => (
                  <tr key={g.id} className={g.ativa ? '' : 'opacity-60'}>
                    <td><span className="font-semibold">{g.nome}</span>{g.sigla && <div className="font-label-md text-label-md text-on-surface-variant">{g.sigla}</div>}</td>
                    <td className="max-w-xl">{g.unidades.length ? g.unidades.map((u) => u.nome).join(', ') : <span className="text-on-surface-variant">Nenhuma</span>}</td>
                    <td>{g.ativa ? <Selo cor="verde">Ativa</Selo> : <Selo>Inativa</Selo>}</td>
                    {admin && (
                      <td className="text-right whitespace-nowrap">
                        <button type="button" className="btn-icone" aria-label={`Editar ${g.nome}`} onClick={() => abrir(g)}><Icone nome="edit" /></button>
                        <button type="button" className="btn-icone hover:!text-error" aria-label={`Excluir ${g.nome}`} onClick={() => excluir(g)}><Icone nome="delete" /></button>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <Modal aberto={!!form} titulo={form?.id ? 'Editar gerência' : 'Nova gerência'} onFechar={() => setForm(null)} largura="max-w-2xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button><button type="submit" form="form-gerencia" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-gerencia" onSubmit={salvar} className="grid grid-cols-1 sm:grid-cols-3 gap-form-element-gap">
            <Alerta className="sm:col-span-3">{erroForm}</Alerta>
            <Campo rotulo="Nome *" className="sm:col-span-2"><input className="campo" required maxLength={120} autoFocus value={form.nome} onChange={(e) => setForm({ ...form, nome: e.target.value })} /></Campo>
            <Campo rotulo="Sigla"><input className="campo" maxLength={30} value={form.sigla} onChange={(e) => setForm({ ...form, sigla: e.target.value })} /></Campo>
            <label className="flex items-center gap-2 sm:col-span-3"><input type="checkbox" checked={form.ativa} onChange={(e) => setForm({ ...form, ativa: e.target.checked })} /> Ativa</label>
            <div className="sm:col-span-3">
              <div className="flex items-end justify-between gap-2 mb-2">
                <span className="rotulo">Unidades ({form.unidadeIds.length})</span>
                <input className="campo !w-60" placeholder="Buscar unidade" value={busca} onChange={(e) => setBusca(e.target.value)} aria-label="Buscar unidade" />
              </div>
              <ul className="max-h-72 overflow-y-auto rounded-lg border border-outline-variant divide-y divide-outline-variant">
                {filtradas.map((u) => {
                  const outra = gerenciaDe[u.id] && gerenciaDe[u.id].id !== form.id ? gerenciaDe[u.id] : null;
                  return (
                    <li key={u.id}>
                      <label className="flex items-center gap-2 px-3 py-2 cursor-pointer hover:bg-surface-container-high">
                        <input type="checkbox" checked={form.unidadeIds.includes(u.id)} onChange={() => marcar(u.id)} />
                        <span className="flex-1">{u.nome}</span>
                        {outra && <span className="font-label-md text-label-md text-on-surface-variant">{form.unidadeIds.includes(u.id) ? 'sai de' : 'em'} {outra.sigla || outra.nome}</span>}
                      </label>
                    </li>
                  );
                })}
              </ul>
            </div>
          </form>
        )}
      </Modal>
    </>
  );
}
