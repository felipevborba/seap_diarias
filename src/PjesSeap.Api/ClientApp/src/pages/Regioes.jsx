import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import { useDados } from '@seap/lib/useDados';

// Regiões de atuação das custódias: o policial escolhe em quais aceita trabalhar ao lançar datas.
export default function Regioes() {
  const admin = usePerfil() === 'ADMIN';
  const avisar = useAviso();
  const { dados, carregando, erro, recarregar } = useDados('/api/cadastros/regioes');
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');

  const salvar = async (e) => {
    e.preventDefault();
    const corpo = { nome: form.nome, ativo: form.ativo };
    const r = form.id ? await api.put(`/api/cadastros/regioes/${form.id}`, corpo) : await api.post('/api/cadastros/regioes', corpo);
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };

  const excluir = async (x) => {
    if (!window.confirm(`Excluir a região "${x.nome}"?`)) return;
    const r = await api.del(`/api/cadastros/regioes/${x.id}`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo="Regiões de atuação" subtitulo="Agrupam os hospitais das custódias. O policial escolhe em quais regiões aceita trabalhar ao lançar suas datas."
        acoes={admin && <button type="button" className="btn-primario" onClick={() => { setErroForm(''); setForm({ nome: '', ativo: true }); }}><Icone nome="add" /> Nova região</button>} />
      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        {carregando && !dados ? <Carregando /> : !dados?.length ? <Vazio icone="map" texto="Nenhuma região cadastrada." /> : (
          <div className="overflow-x-auto">
            <table className="tabela">
              <thead><tr><th>Região</th><th>Situação</th><th className="text-right">Locais</th>{admin && <th />}</tr></thead>
              <tbody>
                {dados.map((x) => (
                  <tr key={x.id}>
                    <td className="font-semibold">{x.nome}</td>
                    <td>{x.ativo ? <Selo cor="verde">Ativa</Selo> : <Selo>Inativa</Selo>}</td>
                    <td className="text-right tabular">{x.locais}</td>
                    {admin && (
                      <td className="text-right whitespace-nowrap">
                        <button type="button" className="btn-icone" aria-label={`Editar ${x.nome}`} onClick={() => { setErroForm(''); setForm({ ...x }); }}><Icone nome="edit" /></button>
                        <button type="button" className="btn-icone hover:!text-error disabled:opacity-30" disabled={x.locais > 0} onClick={() => excluir(x)}
                          aria-label={`Excluir ${x.nome}`} title={x.locais > 0 ? 'Tem locais vinculados: desative em vez de excluir' : 'Excluir'}><Icone nome="delete" /></button>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <Modal aberto={!!form} titulo={form?.id ? 'Editar região' : 'Nova região'} onFechar={() => setForm(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button>
          <button type="submit" form="form-regiao" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-regiao" onSubmit={salvar} className="flex flex-col gap-form-element-gap">
            <Alerta>{erroForm}</Alerta>
            <Campo rotulo="Nome *"><input className="campo" required maxLength={100} value={form.nome} onChange={(e) => setForm({ ...form, nome: e.target.value })} /></Campo>
            <label className="inline-flex items-center gap-2"><input type="checkbox" checked={form.ativo} onChange={(e) => setForm({ ...form, ativo: e.target.checked })} /> Ativa (aparece para o policial ao lançar datas)</label>
          </form>
        )}
      </Modal>
    </>
  );
}
