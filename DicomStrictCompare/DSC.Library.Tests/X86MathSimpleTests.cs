using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DSC.Library;
using DSC.Library.Comparing;

namespace DSC.Library.Tests
{
    /// <summary>
    /// Basic functionality testing, no math, 
    /// can calculate without producing exceptions or nulls on known good data 
    /// </summary>
    [TestClass]
    public class X86MathSimpleTests : HandWrittenComparer
    {

        // Set in Initialize; null! as MSTest builds the class before it runs.
        DoseMatrixOptimal source = null!;
        DoseComparer mathematics = null!;

        byte[] sourceFile = null!;

        Dta dta00a = null!;

        [TestInitialize]
        public void Initialize()
        {
            dta00a = new Dta(false, 0, 0, 0, false);
            mathematics = new HandWrittenComparer();
        }

        [TestMethod]
        public void CanInitialize()
        {
            var testing = new HandWrittenComparer();
            Assert.IsNotNull(testing);
        }

        [TestMethod]
        public void CanCompareAbsolute()
        {
            sourceFile = Properties.Resources.RD_UnitTest_P1Ref_X_100A_10_0_1;
            source = new DoseMatrixOptimal(new EvilDICOM.RT.RTDose(EvilDICOM.Core.DICOMObject.Read(sourceFile)));
            var ret = mathematics.CompareLocal(source, source, dta00a);
            Assert.IsNotNull(ret);
        }

        [TestMethod]
        public void CanCompareRelative()
        {
            sourceFile = Properties.Resources.RD_UnitTest_P1Ref_X_100A_10_0_1;
            source = new DoseMatrixOptimal(new EvilDICOM.RT.RTDose(EvilDICOM.Core.DICOMObject.Read(sourceFile)));
            var ret = mathematics.CompareGlobal(source, source, dta00a);
            Assert.IsNotNull(ret);
        }

        [TestMethod]
        public void CompareAbsoluteResult()
        {
            sourceFile = Properties.Resources.RD_UnitTest_P1_5_mm_X_100A_10_0_5;

            source = new DoseMatrixOptimal(new EvilDICOM.RT.RTDose(EvilDICOM.Core.DICOMObject.Read(sourceFile)));
            SingleComparison result1 = mathematics.CompareLocal(source, source, dta00a);

            Assert.AreEqual(0, result1.TotalFailed); // confirm all voxels are compared 
            Assert.AreEqual(source.Count, result1.TotalCompared); //confirms the number of failed voxels is zero

        }

        [TestMethod]
        public void CompareRelativeResult()
        {
            sourceFile = Properties.Resources.RD_UnitTest_P1_5_mm_X_100A_10_0_5;

            source = new DoseMatrixOptimal(new EvilDICOM.RT.RTDose(EvilDICOM.Core.DICOMObject.Read(sourceFile)));
            SingleComparison result1 = mathematics.CompareGlobal(source, source, dta00a);

            Assert.AreEqual(0, result1.TotalFailed); // confirm all voxels are compared 
            Assert.AreEqual(source.Count, result1.TotalCompared); //confirms the number of failed voxels is zero
        }
    }
}