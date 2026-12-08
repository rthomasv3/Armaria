using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class DictionaryRepository : IDictionaryRepository
{
    private readonly string _connectionString;

    public DictionaryRepository(ServerConfig config)
    {
        Available = File.Exists(config.DictionaryPath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = config.DictionaryPath,
            Mode = SqliteOpenMode.ReadOnly,
        }.ToString();
    }

    public bool Available { get; }

    public List<string> FindLemmas(string form)
    {
        return Strings("SELECT lemma FROM words WHERE lemma = @form COLLATE NOCASE ORDER BY lemma = @form DESC, lemma", form);
    }

    public List<string> IrregularLemmas(string form)
    {
        return Strings("SELECT DISTINCT lemma FROM morphology WHERE morph = @form COLLATE NOCASE ORDER BY lemma", form);
    }

    public List<SenseData> Senses(string lemma)
    {
        List<SenseData> senses = new List<SenseData>();
        using SqliteConnection connection = Open();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT s.pos, s.definition, se.tagcount
            FROM words w
            JOIN senses se ON se.wordid = w.wordid
            JOIN synsets s ON s.synsetid = se.synsetid
            WHERE w.lemma = @lemma
            ORDER BY se.tagcount DESC, length(s.definition), s.synsetid";
        select.Parameters.AddWithValue("@lemma", lemma);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            senses.Add(new SenseData
            {
                PartOfSpeech = reader.GetString(0),
                Gloss = reader.IsDBNull(1) ? "" : reader.GetString(1),
                TagCount = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
            });
        }
        return senses;
    }

    private List<string> Strings(string sql, string form)
    {
        List<string> values = new List<string>();
        using SqliteConnection connection = Open();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = sql;
        select.Parameters.AddWithValue("@form", form);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            values.Add(reader.GetString(0));
        }
        return values;
    }

    private SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
