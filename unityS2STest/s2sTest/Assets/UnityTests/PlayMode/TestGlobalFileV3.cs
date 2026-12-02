using System;
using System.Collections;
using System.Collections.Generic;
using BrainCloud.JsonFx.Json;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine;
using UnityEngine.TestTools;

public class TestGlobalFileV3 : TestFixtureBase
{
    // Static so they survive NUnit's per-test class instantiation; Order keeps the GFV3 sequence.
    private static string _gfv3FolderTreeId = "";
    private static string _gfv3FileId = "";
    private static int _gfv3FileVersion = 1;
    // Unique per run so parallel runs on the same app don't collide.
    private static readonly string Folder = "ut_" + Guid.NewGuid().ToString("N").Substring(0, 12);
    private static readonly string Renamed = Folder + "_renamed";

    // Shared simple callback: increments successCount and signals done.
    void OnSuccess(string response)
    {
        _tc.successCount++;
        _tc.m_done = true;
    }

    // -----------------------------------------------------------------------
    // SysGetGlobalFileList
    // -----------------------------------------------------------------------
    [UnityTest, Order(1)]
    public IEnumerator TestGetGlobalFileList()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysGetGlobalFileList("", true, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysGetGlobalFileList failed", _tc.successCount == 2);

        // the cases below work inside s2s_test_folder; create it if this app doesn't have it yet
        var gfv3 = _tc.context.GlobalFileV3;
        yield return _tc.StartCoroutine(Send(_tc.context, cb => gfv3.SysLookupFolder("s2s_test_folder", cb)));
        if (Status(Last) != 200)
        {
            yield return _tc.StartCoroutine(Send(_tc.context, cb => gfv3.SysCreateFolder("", -1, "s2s_test_folder", "S2S integration test root", false, cb)));
        }
    }

    // -----------------------------------------------------------------------
    // SysLookupFolder
    // -----------------------------------------------------------------------
    [UnityTest, Order(2)]
    public IEnumerator TestLookupFolder()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysLookupFolder("s2s_test_folder", OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysLookupFolder failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysCreateFolder — captures treeId
    // -----------------------------------------------------------------------
    [UnityTest, Order(3)]
    public IEnumerator TestCreateFolder()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysCreateFolder(
            "s2s_test_folder", -1, Folder,
            "S2S integration test folder", false, OnCreateFolderCallback);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysCreateFolder failed", _tc.successCount == 2);
    }

    void OnCreateFolderCallback(string response)
    {
        try
        {
            var r = JsonReader.Deserialize<Dictionary<string, object>>(response);
            var d = (Dictionary<string, object>)r["data"];
            _gfv3FolderTreeId = (string)d["createdTreeId"];
            _tc.successCount++;
        }
        catch (Exception e)
        {
            Debug.LogError($"Could not extract treeId from SysCreateFolder response: {e.Message}");
        }
        _tc.m_done = true;
    }

    // -----------------------------------------------------------------------
    // UploadGlobalFile — captures fileId/version
    // -----------------------------------------------------------------------
    [UnityTest, Order(4)]
    public IEnumerator TestUploadGlobalFile()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        byte[] fileData = System.Text.Encoding.UTF8.GetBytes("Hello from brainCloud S2S file upload test!");
        _tc.context.GlobalFileV3.UploadGlobalFile(
            _gfv3FolderTreeId, "s2s_test_file.txt", true, fileData, OnUploadCallback);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("UploadGlobalFile failed", _tc.successCount == 2);
    }

    void OnUploadCallback(string response)
    {
        try
        {
            var r = JsonReader.Deserialize<Dictionary<string, object>>(response);
            var d = (Dictionary<string, object>)r["data"];
            var fd = (Dictionary<string, object>)d["fileDetails"];
            var ffd = (Dictionary<string, object>)fd["fileDetails"];
            _gfv3FileId = (string)ffd["fileId"];
            _gfv3FileVersion = (int)ffd["version"];
            _tc.successCount++;
        }
        catch (Exception e)
        {
            Debug.LogError($"Could not extract fileId/version from UploadGlobalFile response: {e.Message}");
        }
        _tc.m_done = true;
    }

    // -----------------------------------------------------------------------
    // SysGetFileInfo
    // -----------------------------------------------------------------------
    [UnityTest, Order(5)]
    public IEnumerator TestGetFileInfo()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysGetFileInfo(_gfv3FileId, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysGetFileInfo failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysGetFileInfoSimple
    // -----------------------------------------------------------------------
    [UnityTest, Order(6)]
    public IEnumerator TestGetFileInfoSimple()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysGetFileInfoSimple(
            "s2s_test_folder/" + Folder, "s2s_test_file.txt", OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysGetFileInfoSimple failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysCheckFilenameExists
    // -----------------------------------------------------------------------
    [UnityTest, Order(7)]
    public IEnumerator TestCheckFilenameExists()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysCheckFilenameExists(
            "s2s_test_folder/" + Folder, "s2s_test_file.txt", OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysCheckFilenameExists failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysCheckFullpathFilenameExists
    // -----------------------------------------------------------------------
    [UnityTest, Order(8)]
    public IEnumerator TestCheckFullpathFilenameExists()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysCheckFullpathFilenameExists(
            "s2s_test_folder/" + Folder + "/s2s_test_file.txt", OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysCheckFullpathFilenameExists failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysGetGlobalCDNUrl
    // -----------------------------------------------------------------------
    [UnityTest, Order(9)]
    public IEnumerator TestGetGlobalCDNUrl()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysGetGlobalCDNUrl(_gfv3FileId, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysGetGlobalCDNUrl failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysCopyGlobalFile
    // -----------------------------------------------------------------------
    [UnityTest, Order(10)]
    public IEnumerator TestCopyGlobalFile()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysCopyGlobalFile(
            _gfv3FileId, _gfv3FileVersion, _gfv3FolderTreeId, -1,
            "s2s_file_copy.txt", true, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysCopyGlobalFile failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysMoveGlobalFile
    // -----------------------------------------------------------------------
    [UnityTest, Order(11)]
    public IEnumerator TestMoveGlobalFile()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysMoveGlobalFile(
            _gfv3FileId, _gfv3FileVersion, _gfv3FolderTreeId, -1,
            "s2s_file_moved.txt", true, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysMoveGlobalFile failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysRenameFolder
    // -----------------------------------------------------------------------
    [UnityTest, Order(12)]
    public IEnumerator TestRenameFolder()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysRenameFolder(
            _gfv3FolderTreeId, -1, Renamed, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysRenameFolder failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysDeleteGlobalFiles — cleanup files
    // -----------------------------------------------------------------------
    [UnityTest, Order(13)]
    public IEnumerator TestDeleteGlobalFiles()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysDeleteGlobalFiles(
            _gfv3FolderTreeId, "s2s_test_folder/" + Renamed, -1, true, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        LogResults("SysDeleteGlobalFiles failed", _tc.successCount == 2);
    }

    // -----------------------------------------------------------------------
    // SysDeleteFolder — cleanup folder
    // -----------------------------------------------------------------------
    [UnityTest, Order(14)]
    public IEnumerator TestDeleteFolder()
    {
        _tc.context.Authenticate(OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        _tc.context.GlobalFileV3.SysDeleteFolder(
            _gfv3FolderTreeId, "s2s_test_folder/" + Renamed, -1, true, OnSuccess);
        yield return _tc.StartCoroutine(_tc.Run());
        bool deleted = _tc.successCount == 2;

        // Removes this run's folder if an earlier case failed.
        var gfv3 = _tc.context.GlobalFileV3;
        foreach (var name in new[] { Folder, Renamed })
        {
            string path = "s2s_test_folder/" + name;
            yield return _tc.StartCoroutine(Send(_tc.context, cb => gfv3.SysLookupFolder(path, cb)));
            if (Status(Last) != 200) continue;
            var id = Data(Last).TryGetValue("treeId", out var t) ? t as string : null;
            if (!string.IsNullOrEmpty(id))
                yield return _tc.StartCoroutine(Send(_tc.context, cb => gfv3.SysDeleteFolder(id, path, -1, true, cb)));
        }
        LogResults("SysDeleteFolder failed", deleted);
    }
}
