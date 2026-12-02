using Aspose.Cells;
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DatabaseExtractUtility
{
    static class ExportToExcel
    {
        private static Aspose.Cells.License _cellsLic = null;
        static ExportToExcel()
        {
            try
            {
                _cellsLic = new Aspose.Cells.License();
                _cellsLic.SetLicense("Aspose.Total.lic");
            }
            catch (Exception ex)
            {
                string d = ex.Message;
            }
        }

        public static string ExportDataTable(DataTable data)
        {
            string strFileName = string.Empty;
            try
            {
                System.Windows.Forms.SaveFileDialog browse = new System.Windows.Forms.SaveFileDialog();
                browse.Filter = "Excel files (*xlsx,*.xls)|*.xlsx;*.xls";
                System.Windows.Forms.DialogResult result = browse.ShowDialog();
                strFileName = browse.FileName;
                if (result == System.Windows.Forms.DialogResult.OK)
                {
                    Workbook workbook = new Workbook();
                    try
                    {
                        Worksheet worksheet;
                        if (workbook.Worksheets.Count <= 0)
                        {
                            int i = workbook.Worksheets.Add();
                            worksheet = workbook.Worksheets[i];
                        }
                        else
                        {
                            worksheet = workbook.Worksheets[0];
                        }
                        worksheet.Name = data.TableName;
                        worksheet.Cells.ImportData(data, 0, 0, new ImportTableOptions()
                        {
                            IsFieldNameShown = true
                        });

                        Style style = workbook.CreateStyle();
                        style.Font.IsBold = true;
                        style.ForegroundColor = Color.White;
                        //style.Pattern = BackgroundType.Solid;
                        style.BackgroundColor = Color.Black;

                        // Apply the style to the entire first row
                        for (int col = 0; col < data.Columns.Count; col++)
                        {
                            worksheet.Cells[0, col].SetStyle(style);
                        }


                        // AutoFitColumns is O(cols × rows) — skip it for wide result sets
                        // and fall back to a readable fixed width instead.
                        if (data.Columns.Count <= 60)
                        {
                            worksheet.AutoFitColumns();
                        }
                        else
                        {
                            for (int col = 0; col < data.Columns.Count; col++)
                                worksheet.Cells.SetColumnWidth(col, 20);
                        }

                        workbook.Save(strFileName, SaveFormat.Xlsx);
                    }
                    catch (Exception ex)
                    {
                        string s = ex.Message;
                    }
                    finally
                    {
                        workbook = null;
                    }
                }
            }
            catch (Exception)
            {
                throw;
            }
            return strFileName;
        }

        public static string ExportDataSet(DataSet dataset)
        {
            Workbook workbook = new Workbook();
            string strFileName = string.Empty;
            try
            {
                System.Windows.Forms.SaveFileDialog browse = new System.Windows.Forms.SaveFileDialog();
                browse.Filter = "Excel files (*xlsx,*.xls)|*.xlsx;*.xls";
                System.Windows.Forms.DialogResult result = browse.ShowDialog();
                strFileName = browse.FileName;
                if (result == System.Windows.Forms.DialogResult.OK)
                {

                    for (int i = 0; i < dataset.Tables.Count; i++)
                    {
                        DataTable data = dataset.Tables[i];
                        try
                        {
                            Worksheet worksheet;
                            if (i == 0)
                            {
                                worksheet = workbook.Worksheets[0];
                            }
                            else
                            {
                                int j = workbook.Worksheets.Add();
                                worksheet = workbook.Worksheets[j];
                            }
                            worksheet.Name = data.TableName;
                            worksheet.Cells.ImportData(data, 0, 0, new ImportTableOptions()
                            {
                                IsFieldNameShown = true,
                            });

                            Style style = workbook.CreateStyle();
                            style.Font.IsBold = true;
                            style.ForegroundColor = Color.White;
                            //style.Pattern = BackgroundType.Solid;
                            style.BackgroundColor = Color.Black;

                            // Apply the style to the entire first row
                            for (int col = 0; col < data.Columns.Count; col++)
                            {
                                worksheet.Cells[0, col].SetStyle(style);
                            }


                            if (data.Columns.Count <= 60)
                            {
                                worksheet.AutoFitColumns();
                            }
                            else
                            {
                                for (int col = 0; col < data.Columns.Count; col++)
                                    worksheet.Cells.SetColumnWidth(col, 20);
                            }

                            workbook.Save(strFileName, SaveFormat.Xlsx);
                        }
                        catch (Exception ex)
                        {
                            string s = ex.Message;
                        }
                    }

                }
            }
            catch (Exception)
            {
                throw;
            }
            finally { workbook = null; }
            return strFileName;
        }
    }
}
